using Cowlook.Contracts;
using Cowlook.Core.Broker;
using Cowlook.Core.Configuration;
using Cowlook.Core.Credentials;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Mail;
using Cowlook.Core.Rendering;
using Cowlook.Core.Repositories;
using Cowlook.Server.Services.Mail;
using Cowlook.Server.Services.Sync;
using Microsoft.Extensions.Caching.Memory;

namespace Cowlook.Server.Services.Compose;

internal sealed class SenderService(
    IIdentityRepository identities, IAccountRepository accounts, IFolderRepository folders, IBackEndCredentialProvider credentials, IBroker broker, IMailTransport transport,
    IUnitOfWork unitOfWork, IChangeScopeRepository changes, ChangePublisher publisher, IOutgoingHtmlSanitizer sanitizer, SenderEnforcement enforcement, MessageLimit limit,
    IMemoryCache cache, MailServers servers, HostingOptions hosting, SignaturePictures pictures) : ISenderService
{
    private static readonly TimeSpan DetailsLifetime = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan VerdictLifetime = TimeSpan.FromHours(1);

    public async Task<SenderOptions> GetOptionsAsync(PrincipalScope scope, CancellationToken cancellationToken)
    {
        var all = new List<Identity>();
        var domains = new List<string>();
        var grants = new List<SenderGrant>();
        var stored = await identities.ListAsync(scope, cancellationToken);
        var owned = await accounts.ListAsync(scope, cancellationToken);
        foreach (var account in owned)
        {
            // The mailbox's own address is always there, stored or not, and is the default unless the person has named another.
            var own = stored.Where(identity => identity.AccountId == account.Id).ToList();
            var index = own.FindIndex(identity => identity.Address.Equals(account.Address, StringComparison.OrdinalIgnoreCase));
            var mailbox = index < 0 ? new(account.Id.Value, account.Id, account.Address, account.DisplayName, null, "system", false, null, null, null) : own[index];
            own.RemoveAll(identity => identity == mailbox);
            own.Insert(0, mailbox with { Origin = "system", IsDefault = own.All(identity => !identity.IsDefault) });

            var details = await FindDetailsAsync(account, cancellationToken);
            all.AddRange(own.Select(identity => ToContract(identity) with { Verification = identity.Origin == "system" ? null
                : IsListed(details, identity.Address) ? SenderVerifications.Confirmed : identity.Verification ?? SenderVerifications.Unknown }));
            all.AddRange((details?.Senders ?? []).Where(sender => !sender.Pattern.StartsWith('*') && !own.Any(identity => identity.Address.Equals(sender.Pattern, StringComparison.OrdinalIgnoreCase)))
                .Select(sender => new Identity(null, account.Id.Value, sender.Pattern, account.DisplayName, null, "listed", false, null, null)));
            grants.AddRange((details?.Senders ?? []).Select(sender => new SenderGrant(account.Id.Value, sender.Pattern, sender.Source)));
            domains.Add(AddressPattern.DomainOf(account.Address));
            domains.AddRange(details?.Domains ?? []);
            domains.AddRange((details?.Senders ?? []).Where(sender => sender.Pattern.StartsWith("*@", StringComparison.Ordinal)).Select(sender => sender.Pattern[2..]));
            domains.AddRange(own.Where(identity => identity.Address.StartsWith("*@", StringComparison.Ordinal)).Select(identity => identity.Address[2..]));
        }

        var signatures = (await identities.ListSignaturesAsync(scope, cancellationToken)).Select(signature => new Signature(signature.Id, signature.AccountId.Value, signature.Name, SignaturePictures.Show(signature.Html), signature.IsTemplate));
        return new(all, [.. signatures], [.. domains.Distinct(StringComparer.OrdinalIgnoreCase)], servers.Own.Identities.AllowFreeFormFrom, grants,
            await limit.FindAsync(owned[0].BackEndId, cancellationToken));
    }

    public async Task<SenderVerdict> CheckAsync(PrincipalScope scope, Guid accountId, string address, bool canAsk, CancellationToken cancellationToken, bool isAgain = false)
    {
        address = address.Trim();
        var account = await FindAccountAsync(scope, accountId, cancellationToken);
        var details = await FindDetailsAsync(account, cancellationToken);
        var verdict = await DecideAsync(account, details, address, canAsk, isAgain, cancellationToken);
        await NoteAsync(scope, account, address, verdict, cancellationToken);
        return verdict with
        {
            Warning = verdict is { Verdict: "denied", Reason: "server-refused" } && AddressPattern.HasTag(address) ? "plus-address"
                : verdict.Verdict != "denied" && details is not null && !IsHosted(details, address) ? "domain-not-hosted" : null
        };
    }

    /// <summary>A sender somebody has added keeps the answer, so that the settings can say which ones no longer work.</summary>
    private async Task NoteAsync(PrincipalScope scope, AccountDto account, string address, SenderVerdict verdict, CancellationToken cancellationToken)
    {
        if (ToVerification(verdict) is { } answer && (await identities.ListAsync(scope, cancellationToken)).FirstOrDefault(identity => identity.AccountId == account.Id && identity.Origin != "system"
            && identity.Address.Equals(address, StringComparison.OrdinalIgnoreCase)) is { } identity && identity.Verification != answer)
        {
            await StoreAsync(scope, account.Scope, () => identities.PutAsync(account.Scope, identity with { Verification = answer }, cancellationToken), cancellationToken);
        }
    }

    /// <returns>Null for what says nothing about the mail server, such as a rule of the operator.</returns>
    private static string? ToVerification(SenderVerdict verdict) => verdict switch
    {
        { Verdict: "allowed" } => SenderVerifications.Confirmed,
        { Verdict: "denied", Reason: "server-refused" } => SenderVerifications.Denied,
        _ => null
    };

    /// <summary>Whether mailcow lets the mailbox send from an address, or from all addresses of a pattern. Many servers refuse one with a tag although its address is listed.</summary>
    private static bool IsListed(MailboxDetails? details, string address) => (AddressPattern.IsPattern(address) || !AddressPattern.HasTag(address)) && (details?.Senders ?? []).Any(sender =>
        sender.Source != "catchAll" && (AddressPattern.IsPattern(sender.Pattern) || !AddressPattern.IsPattern(address)) && AddressPattern.Covers(sender.Pattern, address));

    /// <summary>
    /// Whether the mail server serves the domain and therefore signs for it. mailcow lists every address in its own domains; what it accepts
    /// beyond that belongs to a domain it does not know. Somebody who may use any address learns nothing from the list.
    /// </summary>
    private static bool IsHosted(MailboxDetails details, string address) => details.Domains.Concat(details.Senders.Select(sender => AddressPattern.DomainOf(sender.Pattern)))
        .Any(domain => domain == "*" || domain.Equals(AddressPattern.DomainOf(address), StringComparison.OrdinalIgnoreCase));

    private async Task<SenderVerdict> DecideAsync(AccountDto account, MailboxDetails? details, string address, bool canAsk, bool isAgain, CancellationToken cancellationToken)
    {
        if (!AddressPattern.IsAddress(address))
        {
            return new(address, "denied", "invalid");
        }

        if (address.Equals(account.Address, StringComparison.OrdinalIgnoreCase))
        {
            return new(address, "allowed");
        }

        if (IsListed(details, address))
        {
            return new(address, "allowed", "listed");
        }

        if (servers.Find(account.BackEndId) is not { Identities: { AllowFreeFormFrom: true } policy })
        {
            return new(address, "denied", "typing-disabled");
        }

        if (enforcement.IsMissing(account.BackEndId) && !policy.AllowUnenforcedSenders)
        {
            return new(address, "denied", "enforcement-missing");
        }

        var key = (nameof(SenderVerdict), account.Id, address.ToLowerInvariant());
        if (!isAgain && cache.TryGetValue(key, out SenderVerdict? known))
        {
            return known!;
        }

        if (!canAsk || await credentials.FindAsync(account.Scope, cancellationToken) is not { } credential)
        {
            return new(address, "unknown", "check-unavailable");
        }

        var probe = await transport.ProbeAsync(credential, address, account.Address, cancellationToken);

        // Somebody who has added an account of another server has one mailbox there and no more.
        var hasEverything = details?.Senders.Any(sender => sender.Pattern == "*") ?? account.IsPrimary;
        if (probe.ChecksSenders != false || !hasEverything)
        {
            // Somebody who may use every address says nothing about whether the server checks.
            enforcement.Note(account.BackEndId, probe.ChecksSenders);
        }

        var verdict = probe.IsAllowed switch
        {
            true when enforcement.IsMissing(account.BackEndId) && !policy.AllowUnenforcedSenders => new SenderVerdict(address, "denied", "enforcement-missing"),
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

        var isPattern = AddressPattern.IsPattern(request.Address);
        var verdict = isOwn ? null : await (isPattern ? CheckPatternAsync(account, request.Address, cancellationToken) : CheckAsync(scope, request.AccountId, request.Address, canAsk: true, cancellationToken));
        if (verdict is { Verdict: "denied" })
        {
            throw new RequestRefusedException(ProblemCodes.SenderNotGranted, verdict.Detail);
        }

        if (request.SentFolder is { } folderId && (await folders.ListAsync(scope, [account.Id], cancellationToken)).All(folder => folder.Id.Value != folderId || !folder.IsSelectable))
        {
            throw new ResourceNotFoundException("folder");
        }

        return await StoreAsync(scope, account.Scope, () => identities.PutAsync(account.Scope, new(existing?.Id ?? Guid.CreateVersion7(), account.Id, request.Address, Clean(request.DisplayName),
            Clean(request.ReplyTo), isOwn ? "system" : "user", request.IsDefault && !isPattern, request.SignatureForNew, request.SignatureForReply, existing?.LastUsedAt,
            request.SentFolder, request.IsHidden && !request.IsDefault, verdict is null ? null : ToVerification(verdict) ?? existing?.Verification), cancellationToken), cancellationToken);
    }

    public async Task<SenderOptions> DeleteIdentityAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken) =>
        (await identities.ListAsync(scope, cancellationToken)).FirstOrDefault(identity => identity.Id == id && identity.Origin != "system") is not { } existing
            ? await GetOptionsAsync(scope, cancellationToken)
            : await StoreAsync(scope, new(scope.PrincipalId, existing.AccountId), () => identities.DeleteAsync(new(scope.PrincipalId, existing.AccountId), id, cancellationToken), cancellationToken);

    public async Task<SenderOptions> PutSignatureAsync(PrincipalScope scope, SignatureRequest request, CancellationToken cancellationToken)
    {
        var account = await FindAccountAsync(scope, request.AccountId, cancellationToken);
        var known = await pictures.ListAsync(scope, cancellationToken);
        var html = sanitizer.Sanitize(request.Html, new()
        {
            PublicUrl = hosting.PublicUrl.AbsoluteUri,
            ContentIdOf = address => SignaturePictures.Find(address) is { } picture && known.Contains(picture) ? SignaturePictures.ContentIdOf(picture) : null
        }).OrRefuse().Html;
        return await StoreAsync(scope, account.Scope,
            () => identities.PutSignatureAsync(account.Scope, new(request.Id ?? Guid.CreateVersion7(), account.Id, request.Name.Trim(), html, request.IsTemplate), cancellationToken), cancellationToken);
    }

    public async Task<SenderOptions> DeleteSignatureAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken) =>
        (await identities.ListSignaturesAsync(scope, cancellationToken)).FirstOrDefault(signature => signature.Id == id) is not { } existing
            ? await GetOptionsAsync(scope, cancellationToken)
            : await StoreAsync(scope, new(scope.PrincipalId, existing.AccountId), () => identities.DeleteSignatureAsync(new(scope.PrincipalId, existing.AccountId), id, cancellationToken), cancellationToken);

    public Task<DraftAttachment> AddPictureAsync(PrincipalScope scope, string name, Stream content, CancellationToken cancellationToken) => pictures.AddAsync(scope, name, content, cancellationToken);

    public Task<MessageFile> OpenPictureAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken) => pictures.OpenAsync(scope, id, cancellationToken);

    private static Identity ToContract(IdentityDto identity) => new(identity.Id, identity.AccountId.Value, identity.Address, identity.DisplayName, identity.ReplyTo,
        identity.Origin, identity.IsDefault, identity.SignatureForNew, identity.SignatureForReply, identity.SentFolder, identity.IsHidden);

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    /// <summary>The mail server is asked about an address that only somebody with the whole pattern may use.</summary>
    private async Task<SenderVerdict> CheckPatternAsync(AccountDto account, string pattern, CancellationToken cancellationToken)
    {
        var details = await FindDetailsAsync(account, cancellationToken);
        return IsListed(details, pattern)
            ? new(pattern, "allowed", "listed") : await DecideAsync(account, details, AddressPattern.CreateExample(pattern), canAsk: true, isAgain: false, cancellationToken);
    }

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

    /// <returns>What mailcow lists for the mailbox, or null if it cannot be asked right now. Nobody can be asked about another server.</returns>
    private async Task<MailboxDetails?> FindDetailsAsync(AccountDto account, CancellationToken cancellationToken)
    {
        if (account.BackEndId != servers.Own.Id)
        {
            return null;
        }

        if (cache.TryGetValue((nameof(MailboxDetails), account.Id), out MailboxDetails? known))
        {
            return known;
        }

        try
        {
            if (await credentials.FindAsync(account.Scope, cancellationToken) is not { } credential)
            {
                return null;
            }

            var details = await broker.GetMailboxAsync(credential.GrantId, cancellationToken);
            return cache.Set((nameof(MailboxDetails), account.Id), details, DetailsLifetime);
        }
        catch (BrokerUnavailableException)
        {
            return null;
        }
    }
}
