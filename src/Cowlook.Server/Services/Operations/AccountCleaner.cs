using Cowlook.Contracts;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Cowlook.Server.Services.Compose;
using Cowlook.Server.Services.Mail;
using Cowlook.Server.Services.Sync;

namespace Cowlook.Server.Services.Operations;

/// <summary>
/// Removes what cowlook keeps about a mailbox, in the store and on the disk: the cache of it, or the person with everything.
/// It works in scopes of its own, so it can be called from everywhere.
/// </summary>
internal sealed partial class AccountCleaner(
    IServiceScopeFactory scopes, IMailboxEngine engine, MessageCache cache, ComposeFiles files, ChangeHub hub, TimeProvider clock, ILogger<AccountCleaner> logger)
{
    /// <summary>The person has not been here for a long time.</summary>
    public const string Unused = "unused";

    public const string MailboxGone = "mailbox-gone";

    /// <summary>Another mailbox was created under the same address.</summary>
    public const string MailboxRecreated = "mailbox-recreated";

    public const string Operator = "operator";

    /// <summary>Removes what the mail server has as well. Settings, drafts and waiting messages stay (architecture/06, section 9.2).</summary>
    /// <returns>How many messages were removed.</returns>
    public async Task<int> PurgeAsync(AccountScope account, string reason, CancellationToken cancellationToken)
    {
        // Whoever still reads the mailbox would fill the cache while it is emptied.
        await engine.DropAsync(account);
        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        services.GetRequiredService<DataScope>().Bind(new SystemScope(account));
        var removed = await services.GetRequiredService<IRetentionRepository>().PurgeCacheAsync(account, cancellationToken);
        cache.Forget(account.AccountId);

        // Somebody who came in the middle knows folders that are gone by now. The next request begins anew.
        await engine.DropAsync(account);
        await WriteAuditAsync(services, new(clock.GetUtcNow(), AuditEvents.DataPurged, reason, account.PrincipalId, account.AccountId), cancellationToken);

        // An open browser shows an empty mailbox for a moment and then everything anew.
        await services.GetRequiredService<ChangePublisher>().PublishAsync(account, [StateTypes.Folder, StateTypes.Message], null, null, cancellationToken);
        LogPurged(account.AccountId.Value, reason, removed);
        return removed;
    }

    /// <summary>Removes an account somebody has added, with its drafts and messages on their way. The mailbox itself is not touched.</summary>
    public async Task RemoveAccountAsync(AccountDto account, CancellationToken cancellationToken)
    {
        var principal = new PrincipalScope(account.PrincipalId);
        await engine.DropAsync(account.Scope);
        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        services.GetRequiredService<DataScope>().Bind(principal);
        var operations = (await services.GetRequiredService<IOutboxRepository>().ListAsync(principal, DateTimeOffset.MinValue, cancellationToken)).Where(operation => operation.AccountId == account.Id).ToArray();

        // In small steps first. A large mailbox in one would keep the database busy for long.
        await services.GetRequiredService<IRetentionRepository>().PurgeCacheAsync(account.Scope, cancellationToken);
        await using (var transaction = await services.GetRequiredService<IUnitOfWork>().BeginAsync(cancellationToken))
        {
            await services.GetRequiredService<IChangeScopeRepository>().AdvanceAsync(principal, StateTypes.Account, cancellationToken);
            await services.GetRequiredService<IAccountRepository>().DeleteAsync(account.Scope, cancellationToken);
            services.GetRequiredService<IAuditRepository>().Add(new(clock.GetUtcNow(), AuditEvents.AccountUnlinked, account.BackEndId, account.PrincipalId, account.Id, Detail: account.Address));
            await transaction.CommitAsync(cancellationToken);
        }

        // Somebody who came in the middle begins to work for an account that is gone.
        await engine.DropAsync(account.Scope);
        cache.Forget(account.Id);
        files.Forget(account.Id);
        foreach (var operation in operations)
        {
            ComposeFiles.Delete(files.PathOfMessage(operation.Id));
        }

        await services.GetRequiredService<ChangePublisher>().PublishAsync(principal, StateTypes.Account, cancellationToken);
    }

    /// <summary>Removes a person with everything: sessions, access, settings, drafts, messages on their way, cache and files (06, section 9.4).</summary>
    public async Task RemoveAsync(PrincipalScope principal, string reason, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        services.GetRequiredService<DataScope>().Bind(principal);
        var accounts = await services.GetRequiredService<IAccountRepository>().ListAsync(principal, cancellationToken);
        foreach (var account in accounts)
        {
            await engine.DropAsync(account.Scope);
        }

        // The mailbox itself is not touched, and the broker takes back an app password that the server does not name any more.
        var operations = await services.GetRequiredService<IOutboxRepository>().ListAsync(principal, DateTimeOffset.MinValue, cancellationToken);
        await using (var transaction = await services.GetRequiredService<IUnitOfWork>().BeginAsync(cancellationToken))
        {
            await services.GetRequiredService<IPrincipalRepository>().DeleteAsync(principal, cancellationToken);
            services.GetRequiredService<IAuditRepository>().Add(new(clock.GetUtcNow(), AuditEvents.PrincipalRemoved, reason, principal.PrincipalId));
            await transaction.CommitAsync(cancellationToken);
        }

        hub.Publish(principal.PrincipalId, new(EndReason: SignInReasons.MailboxUnavailable));

        // If the process ends in between, the clean-up finds files that belong to nobody.
        foreach (var account in accounts)
        {
            cache.Forget(account.Id);
            files.Forget(account.Id);
        }

        foreach (var operation in operations)
        {
            ComposeFiles.Delete(files.PathOfMessage(operation.Id));
        }

        LogRemoved(principal.PrincipalId.Value, reason);
    }

    private static async Task WriteAuditAsync(IServiceProvider services, AuditEventDto line, CancellationToken cancellationToken)
    {
        await using var transaction = await services.GetRequiredService<IUnitOfWork>().BeginAsync(cancellationToken);
        services.GetRequiredService<IAuditRepository>().Add(line);
        await transaction.CommitAsync(cancellationToken);
    }

    [LoggerMessage(910, LogLevel.Information, "The cache of account {AccountId} was removed ({Reason}): {Messages} messages.", EventName = "CachePurged")]
    private partial void LogPurged(Guid accountId, string reason, int messages);

    [LoggerMessage(911, LogLevel.Information, "Everything of principal {PrincipalId} was removed ({Reason}).", EventName = "PrincipalRemoved")]
    private partial void LogRemoved(Guid principalId, string reason);
}
