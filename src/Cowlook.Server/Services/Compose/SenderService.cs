using Cowlook.Contracts;
using Cowlook.Core.Broker;
using Cowlook.Core.Configuration;
using Cowlook.Core.Credentials;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Mail;
using Cowlook.Core.Rendering;
using Cowlook.Core.Repositories;
using Cowlook.Server.Services.Sync;
using Microsoft.Extensions.Caching.Memory;

namespace Cowlook.Server.Services.Compose;

internal sealed class SenderService(
    IIdentityRepository identities, IAccountRepository accounts, IBackEndCredentialProvider credentials, IBroker broker, IMailTransport transport,
    IUnitOfWork unitOfWork, IChangeScopeRepository changes, ChangePublisher publisher, IOutgoingHtmlSanitizer sanitizer, SenderEnforcement enforcement,
    IMemoryCache cache, BackEndOptions backEnd, HostingOptions hosting) : ISenderService
{
    private static readonly TimeSpan DetailsLifetime = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan VerdictLifetime = TimeSpan.FromHours(1);

    public async Task<SenderOptions> GetOptionsAsync(PrincipalScope scope, CancellationToken cancellationToken)
    {
        var all = new List<Identity>();
        var domains = new List<string>();
        var stored = await identities.ListAsync(scope, cancellationToken);
        foreach (var account in await accounts.ListAsync(scope, cancellationToken))
        {
            // The mailbox's own address is always there, stored or not, and is the default unless the person has named another.
            var own = stored.Where(identity => identity.AccountId == account.Id).ToList();
            var index = own.FindIndex(identity => identity.Address.Equals(account.Address, StringComparison.OrdinalIgnoreCase));
            var mailbox = index < 0 ? new(account.Id.Value, account.Id, account.Address, account.DisplayName, null, "system", false, null, null, null) : own[index];
            own.RemoveAll(identity => identity == mailbox);
            own.Insert(0, mailbox with { Origin = "system", IsDefault = own.All(identity => !identity.IsDefault) });

            all.AddRange(own.Select(ToContract));
            var details = await FindDetailsAsync(account.Scope, cancellationToken);
            all.AddRange((details?.Senders ?? []).Where(sender => !sender.Pattern.StartsWith('*') && !own.Any(identity => identity.Address.Equals(sender.Pattern, StringComparison.OrdinalIgnoreCase)))
                .Select(sender => new Identity(null, account.Id.Value, sender.Pattern, account.DisplayName, null, "listed", false, null, null)));
            domains.Add(DomainOf(account.Address));
            domains.AddRange(details?.Domains ?? []);
            domains.AddRange((details?.Senders ?? []).Where(sender => sender.Pattern.StartsWith("*@", StringComparison.Ordinal)).Select(sender => sender.Pattern[2..]));
        }

        var signatures = (await identities.ListSignaturesAsync(scope, cancellationToken)).Select(signature => new Signature(signature.Id, signature.AccountId.Value, signature.Name, signature.Html, signature.IsTemplate));
        return new(all, [.. signatures], [.. domains.Distinct(StringComparer.OrdinalIgnoreCase)], backEnd.Identities.AllowFreeFormFrom);
    }

    public async Task<SenderVerdict> CheckAsync(PrincipalScope scope, Guid accountId, string address, bool canAsk, CancellationToken cancellationToken, bool isAgain = false)
    {
        address = address.Trim();
        var account = await FindAccountAsync(scope, accountId, cancellationToken);
        if (!AddressPattern.IsAddress(address))
        {
            return new(address, "denied", "invalid");
        }

        if (address.Equals(account.Address, StringComparison.OrdinalIgnoreCase))
        {
            return new(address, "allowed");
        }

        var details = await FindDetailsAsync(account.Scope, cancellationToken);
        if (!AddressPattern.HasTag(address) && (details?.Senders ?? []).Any(sender => sender.Source != "catchAll" && AddressPattern.Covers(sender.Pattern, address)))
        {
            return new(address, "allowed", "listed");
        }

        if (!backEnd.Identities.AllowFreeFormFrom)
        {
            return new(address, "denied", "typing-disabled");
        }

        if (enforcement.IsMissing && !backEnd.Identities.AllowUnenforcedSenders)
        {
            return new(address, "denied", "enforcement-missing");
        }

        var key = (nameof(SenderVerdict), accountId, address.ToLowerInvariant());
        if (!isAgain && cache.TryGetValue(key, out SenderVerdict? known))
        {
            return known!;
        }

        if (!canAsk || await credentials.FindAsync(account.Scope, cancellationToken) is not { } credential)
        {
            return new(address, "unknown", "check-unavailable");
        }

        var probe = await transport.ProbeAsync(credential, address, cancellationToken);
        var hasEverything = details?.Senders.Any(sender => sender.Pattern == "*") ?? true;
        if (probe.ChecksSenders != false || !hasEverything)
        {
            // Somebody who may use every address says nothing about whether the server checks.
            enforcement.Note(probe.ChecksSenders);
        }

        var verdict = probe.IsAllowed switch
        {
            true when enforcement.IsMissing && !backEnd.Identities.AllowUnenforcedSenders => new SenderVerdict(address, "denied", "enforcement-missing"),
            true => new(address, "allowed", "server-accepted"),
            false => new(address, "denied", "server-refused", probe.Reply),
            _ => new(address, "unknown", "check-unavailable", probe.Reply)
        };
        if (probe.IsAllowed is not null)
        {
            cache.Set(key, verdict, VerdictLifetime);
        }

        return verdict;
    }

    public async Task<SenderOptions> PutIdentityAsync(PrincipalScope scope, IdentityRequest request, CancellationToken cancellationToken)
    {
        var account = await FindAccountAsync(scope, request.AccountId, cancellationToken);
        var isOwn = request.Address.Equals(account.Address, StringComparison.OrdinalIgnoreCase);
        var existing = (await identities.ListAsync(scope, cancellationToken)).FirstOrDefault(identity => identity.Id == request.Id
            || (identity.AccountId == account.Id && identity.Address.Equals(request.Address, StringComparison.OrdinalIgnoreCase)));
        if (existing is not null && !existing.Address.Equals(request.Address, StringComparison.OrdinalIgnoreCase))
        {
            throw new RequestRefusedException(ProblemCodes.AlreadyExists, "The address of an identity cannot change. Add another one.");
        }

        if (!isOwn && await CheckAsync(scope, request.AccountId, request.Address, canAsk: true, cancellationToken) is { Verdict: "denied" } verdict)
        {
            throw new RequestRefusedException(ProblemCodes.SenderNotGranted, verdict.Detail);
        }

        return await StoreAsync(scope, account.Scope, () => identities.PutAsync(account.Scope, new(existing?.Id ?? Guid.CreateVersion7(), account.Id, request.Address, Clean(request.DisplayName),
            Clean(request.ReplyTo), isOwn ? "system" : "user", request.IsDefault, request.SignatureForNew, request.SignatureForReply, existing?.LastUsedAt), cancellationToken), cancellationToken);
    }

    public async Task<SenderOptions> DeleteIdentityAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken) =>
        (await identities.ListAsync(scope, cancellationToken)).FirstOrDefault(identity => identity.Id == id && identity.Origin != "system") is not { } existing
            ? await GetOptionsAsync(scope, cancellationToken)
            : await StoreAsync(scope, new(scope.PrincipalId, existing.AccountId), () => identities.DeleteAsync(new(scope.PrincipalId, existing.AccountId), id, cancellationToken), cancellationToken);

    public async Task<SenderOptions> PutSignatureAsync(PrincipalScope scope, SignatureRequest request, CancellationToken cancellationToken)
    {
        var account = await FindAccountAsync(scope, request.AccountId, cancellationToken);
        var html = sanitizer.Sanitize(request.Html, new() { PublicUrl = hosting.PublicUrl.AbsoluteUri }).Html;
        return await StoreAsync(scope, account.Scope,
            () => identities.PutSignatureAsync(account.Scope, new(request.Id ?? Guid.CreateVersion7(), account.Id, request.Name.Trim(), html, request.IsTemplate), cancellationToken), cancellationToken);
    }

    public async Task<SenderOptions> DeleteSignatureAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken) =>
        (await identities.ListSignaturesAsync(scope, cancellationToken)).FirstOrDefault(signature => signature.Id == id) is not { } existing
            ? await GetOptionsAsync(scope, cancellationToken)
            : await StoreAsync(scope, new(scope.PrincipalId, existing.AccountId), () => identities.DeleteSignatureAsync(new(scope.PrincipalId, existing.AccountId), id, cancellationToken), cancellationToken);

    private static Identity ToContract(IdentityDto identity) => new(identity.Id, identity.AccountId.Value, identity.Address, identity.DisplayName, identity.ReplyTo,
        identity.Origin, identity.IsDefault, identity.SignatureForNew, identity.SignatureForReply);

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static string DomainOf(string address) => address[(address.LastIndexOf('@') + 1)..];

    private async Task<SenderOptions> StoreAsync(PrincipalScope scope, AccountScope account, Func<Task> work, CancellationToken cancellationToken)
    {
        await using (var transaction = await unitOfWork.BeginAsync(cancellationToken))
        {
            await changes.AdvanceAsync(account, StateTypes.Identity, cancellationToken);
            await work();
            await transaction.CommitAsync(cancellationToken);
        }

        await publisher.PublishAsync(account, [StateTypes.Identity], null, null, cancellationToken);
        return await GetOptionsAsync(scope, cancellationToken);
    }

    private async Task<AccountDto> FindAccountAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken) =>
        (await accounts.ListAsync(scope, cancellationToken)).FirstOrDefault(account => account.Id.Value == id) ?? throw new ResourceNotFoundException("account");

    /// <returns>What mailcow lists for the mailbox, or null if it cannot be asked right now.</returns>
    private async Task<MailboxDetails?> FindDetailsAsync(AccountScope account, CancellationToken cancellationToken)
    {
        if (cache.TryGetValue((nameof(MailboxDetails), account.AccountId), out MailboxDetails? known))
        {
            return known;
        }

        try
        {
            if (await credentials.FindAsync(account, cancellationToken) is not { } credential)
            {
                return null;
            }

            var details = await broker.GetMailboxAsync(credential.GrantId, cancellationToken);
            return cache.Set((nameof(MailboxDetails), account.AccountId), details, DetailsLifetime);
        }
        catch (BrokerUnavailableException)
        {
            return null;
        }
    }
}
