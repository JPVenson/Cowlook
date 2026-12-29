using Cowlook.Contracts;
using Cowlook.Core.Configuration;
using Cowlook.Core.Credentials;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Mail;
using Cowlook.Core.Repositories;
using Cowlook.Server.Services.Compose;
using Cowlook.Server.Services.Groupware;
using Cowlook.Server.Services.Operations;
using Cowlook.Server.Services.Sync;
using Microsoft.Extensions.Caching.Memory;

namespace Cowlook.Server.Services;

internal sealed class AccountLinkService(
    IAccountRepository accounts, IAccountCredentialRepository credentials, IChangeScopeRepository changes, IAuditRepository audit, IUnitOfWork unitOfWork, AccountPasswordProtector protector,
    MailServers servers, IMailStoreFactory stores, IMailTransport transport, SenderEnforcement enforcement, IMailboxEngine engine, IGroupwareEngine groupware, AccountCleaner cleaner, ChangePublisher publisher, IMemoryCache cache,
    TimeProvider clock) : IAccountLinkService
{
    /// <summary>Each of them has two connections while the person is here.</summary>
    private const int MaxLinked = 10;

    /// <summary>
    /// A server shuts out whoever tries wrong passwords again and again, and for it everybody here is the same caller. So one person must not
    /// be able to do that to the others.
    /// </summary>
    private const int MaxRefusals = 5;

    private static readonly TimeSpan RefusalWindow = TimeSpan.FromMinutes(15);

    /// <summary>Somebody looks at the dialog meanwhile.</summary>
    private static readonly TimeSpan LongestCheck = TimeSpan.FromSeconds(25);

    public IReadOnlyList<LinkableServer> ListServers() =>
        [.. servers.Linkable.Select(server => new LinkableServer(server.Id, server.DisplayName, server.Filters.Endpoint is not null, server.Dav is not null))];

    public async Task LinkAsync(PrincipalScope scope, AccountLinkRequest request, CancellationToken cancellationToken)
    {
        var known = await accounts.ListAsync(scope, cancellationToken);
        if (known.Any(account => account.Id.Value == request.Id))
        {
            // The same request again.
            return;
        }

        var server = servers.Linkable.FirstOrDefault(server => server.Id == request.BackendId) ?? throw new ResourceNotFoundException("back end");
        var address = request.Address.Trim();
        if (!AddressPattern.IsAddress(address))
        {
            throw new RequestRefusedException(ProblemCodes.BadRequest, "An address is needed.");
        }

        var login = string.IsNullOrWhiteSpace(request.UserName) ? address : request.UserName.Trim();
        if (known.Any(account => account.BackEndId == server.Id && account.Subject.Equals(login, StringComparison.OrdinalIgnoreCase)))
        {
            throw new RequestRefusedException(ProblemCodes.AlreadyExists);
        }

        if (known.Count(account => !account.IsPrimary) >= MaxLinked)
        {
            throw new RequestRefusedException(ProblemCodes.LimitExceeded, $"More than {MaxLinked} added accounts are not possible.");
        }

        var credential = new BackEndCredential(login, request.Password, NewGrant(), server.Id);
        await CheckAsync(scope, credential, address, cancellationToken);
        var now = clock.GetUtcNow();
        var added = new AccountDto(new(request.Id), scope.PrincipalId, server.Id, server.Type, login, address,
            known.FirstOrDefault(account => account.IsPrimary)?.DisplayName, IsPrimary: false, CreatedAt: now);
        try
        {
            await using var transaction = await unitOfWork.BeginAsync(cancellationToken);
            await changes.AdvanceAsync(scope, StateTypes.Account, cancellationToken);
            accounts.Add(added);
            changes.Add(added.Scope);
            credentials.Add(new(added.Scope, credential.GrantId, protector.Protect(request.Password), now));
            audit.Add(new(now, AuditEvents.AccountLinked, server.Id, scope.PrincipalId, added.Id, Detail: address));
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DuplicateKeyException)
        {
            throw new RequestRefusedException(ProblemCodes.AlreadyExists);
        }

        engine.RequestSync(added.Scope);
        groupware.NoteAccount(scope);
        await publisher.PublishAsync(scope, StateTypes.Account, cancellationToken);
    }

    public async Task SetPasswordAsync(PrincipalScope scope, Guid accountId, string password, CancellationToken cancellationToken)
    {
        var account = (await accounts.ListAsync(scope, cancellationToken)).FirstOrDefault(account => account.Id.Value == accountId && !account.IsPrimary)
            ?? throw new ResourceNotFoundException("account");
        var credential = new BackEndCredential(account.Subject, password, NewGrant(), account.BackEndId);
        await CheckAsync(scope, credential, account.Address, cancellationToken);
        var now = clock.GetUtcNow();
        await using (var transaction = await unitOfWork.BeginAsync(cancellationToken))
        {
            await changes.AdvanceAsync(scope, StateTypes.Account, cancellationToken);
            await credentials.DeleteAsync(account.Scope, cancellationToken);
            credentials.Add(new(account.Scope, credential.GrantId, protector.Protect(password), now));
            audit.Add(new(now, AuditEvents.AccountPasswordChanged, account.BackEndId, scope.PrincipalId, account.Id));
            await transaction.CommitAsync(cancellationToken);
        }

        // Connections with the former password end, and what was waiting for the new one begins.
        await engine.DropAsync(account.Scope);
        engine.RequestSync(account.Scope);
        groupware.NoteAccount(scope);
        await publisher.PublishAsync(scope, StateTypes.Account, cancellationToken);
    }

    public async Task UnlinkAsync(PrincipalScope scope, Guid accountId, CancellationToken cancellationToken)
    {
        if ((await accounts.ListAsync(scope, cancellationToken)).FirstOrDefault(account => account.Id.Value == accountId) is not { } account)
        {
            return;
        }

        if (account.IsPrimary)
        {
            throw new RequestRefusedException(ProblemCodes.PolicyViolation, "Nobody can remove the account they sign in with.");
        }

        await cleaner.RemoveAccountAsync(account, cancellationToken);
    }

    public async Task NoteRefusedAsync(AccountScope scope, string grantId, CancellationToken cancellationToken)
    {
        var principal = new PrincipalScope(scope.PrincipalId);
        var now = clock.GetUtcNow();
        await using (var transaction = await unitOfWork.BeginAsync(cancellationToken))
        {
            if (!await credentials.NoteRefusedAsync(scope, grantId, now, cancellationToken))
            {
                return;
            }

            await changes.AdvanceAsync(principal, StateTypes.Account, cancellationToken);
            audit.Add(new(now, AuditEvents.AccountPasswordRefused, Reason: null, scope.PrincipalId, scope.AccountId));
            await transaction.CommitAsync(cancellationToken);
        }

        await publisher.PublishAsync(principal, StateTypes.Account, cancellationToken);
    }

    private static string NewGrant() => $"entered-{Guid.CreateVersion7():N}";

    /// <summary>Signs in once for reading and once for sending. Only the first has to work, because it is the one that shows whose mailbox it is.</summary>
    private async Task CheckAsync(PrincipalScope scope, BackEndCredential credential, string address, CancellationToken cancellationToken)
    {
        var key = (nameof(AccountLinkService), scope.PrincipalId);
        if (cache.TryGetValue(key, out int refusals) && refusals >= MaxRefusals)
        {
            throw new RequestRefusedException(ProblemCodes.RateLimited, "Too many wrong passwords. Try again in a quarter of an hour.");
        }

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(LongestCheck);
        try
        {
            await using (var store = stores.Create())
            {
                await store.ConnectAsync(credential, limit.Token);
            }

            var probe = await transport.ProbeAsync(credential, address, address, limit.Token);
            enforcement.Note(credential.BackEndId, probe.ChecksSenders);
            if (probe.IsAllowed == false)
            {
                // The name to sign in with is right, but the address belongs to somebody else.
                throw new RequestRefusedException(ProblemCodes.SenderNotGranted, probe.Reply);
            }
        }
        catch (CredentialRefusedException exception)
        {
            cache.Set(key, refusals + 1, RefusalWindow);
            throw new RequestRefusedException(ProblemCodes.CredentialsRefused, exception.Message);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new BackEndUnavailableException("The mail server did not answer in time.");
        }
    }
}
