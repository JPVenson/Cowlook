using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Microsoft.EntityFrameworkCore;

namespace Cowlook.Persistence.Repositories;

internal sealed class RetentionRepository(CowlookDbContext database, DataScope dataScope) : IRetentionRepository
{
    // Small enough that nobody waits long for a lock, and that the log of the database does not swell.
    private const int BatchSize = 5000;

    public async Task<IReadOnlyList<AccountScope>> ListUnusedAsync(
        DateTimeOffset signedInBefore, IReadOnlyCollection<string> backEndIds, DateTimeOffset removedBefore, CancellationToken cancellationToken) =>
        await database.Accounts.Unscoped("accounts nobody uses any more")
            .Where(account => database.Principals.Any(principal => principal.Id == account.PrincipalId
                && (principal.LastSignInAt ?? principal.CreatedAt) < (backEndIds.Contains(account.BackEndId) ? signedInBefore : removedBefore)))
            .Where(account => !database.Sessions.Any(session => session.PrincipalId == account.PrincipalId && session.EndedAt == null))
            .Where(account => database.Folders.Any(folder => folder.AccountId == account.Id) || database.ThreadRefs.Any(thread => thread.AccountId == account.Id)
                || database.People.Any(person => person.PrincipalId == account.PrincipalId))
            .Select(account => new AccountScope(new PrincipalId(account.PrincipalId), new AccountId(account.Id)))
            .ToArrayAsync(cancellationToken);

    public async Task<int> PurgeCacheAsync(AccountScope scope, CancellationToken cancellationToken)
    {
        // The owner filters of the context do not reach hand-written SQL.
        if (!dataScope.Includes(scope))
        {
            throw new ResourceNotFoundException("account");
        }

        // First of all, so that nobody takes what is still there for the present state.
        var (principal, account) = (scope.PrincipalId.Value, scope.AccountId.Value);
        if (await database.ChangeScopes.Where(row => row.ScopeId == account && row.PrincipalId == principal).ExecuteUpdateAsync(
            set => set.SetProperty(row => row.Generation, row => row.Generation + 1).SetProperty(row => row.Counter, row => row.Counter + 1), cancellationToken) == 0)
        {
            throw new ResourceNotFoundException("account");
        }

        int removed = 0, batch;
        do
        {
            batch = await database.Database.ExecuteSqlAsync($"""
                DELETE FROM cache.message WHERE account_id = {account}
                    AND id IN (SELECT id FROM cache.message WHERE account_id = {account} ORDER BY id LIMIT {BatchSize})
                """, cancellationToken);
            removed += batch;
        }
        while (batch == BatchSize);
        do
        {
            batch = await database.Database.ExecuteSqlAsync($"""
                DELETE FROM cache.thread_ref WHERE account_id = {account}
                    AND ref_key IN (SELECT ref_key FROM cache.thread_ref WHERE account_id = {account} ORDER BY ref_key LIMIT {BatchSize})
                """, cancellationToken);
        }
        while (batch == BatchSize);

        await database.Folders.Where(row => row.AccountId == account && row.Container!.Account!.PrincipalId == principal).ExecuteDeleteAsync(cancellationToken);

        // Entries, occurrences and contacts go with the calendars and books they are in.
        await database.Calendars.Where(row => row.AccountId == account && row.Account!.PrincipalId == principal).ExecuteDeleteAsync(cancellationToken);
        await database.AddressBooks.Where(row => row.AccountId == account && row.Account!.PrincipalId == principal).ExecuteDeleteAsync(cancellationToken);
        await database.GroupwareAccounts.Where(row => row.AccountId == account && row.Account!.PrincipalId == principal).ExecuteDeleteAsync(cancellationToken);

        // Suggestions come from the mail of the mailbox the person signs in with.
        await database.People.Where(row => row.PrincipalId == principal && database.Accounts.Any(primary => primary.Id == account && primary.IsPrimary))
            .ExecuteDeleteAsync(cancellationToken);
        return removed;
    }

    public Task<int> DeleteMissingFoldersAsync(DateTimeOffset missingBefore, CancellationToken cancellationToken) =>
        database.Containers.Unscoped("folders that are gone for long").Where(row => row.MissingSince < missingBefore).ExecuteDeleteAsync(cancellationToken);

    public Task<int> DeleteUnusedPicturesAsync(DateTimeOffset addedBefore, CancellationToken cancellationToken) =>
        database.SignaturePictures.Unscoped("pictures no signature shows").Where(picture => picture.AddedAt < addedBefore
            && !database.Signatures.Any(text => text.Account!.PrincipalId == picture.PrincipalId && text.Html.Contains(picture.Id.ToString().Replace("-", ""))))
            .ExecuteDeleteAsync(cancellationToken);

    public Task<bool> HasAccountsAsync(CancellationToken cancellationToken) =>
        database.Accounts.Unscoped("whether anybody is known").AnyAsync(cancellationToken);

    public async Task<IReadOnlySet<AccountId>> FindAccountsAsync(IReadOnlyCollection<AccountId> candidates, CancellationToken cancellationToken)
    {
        var ids = candidates.Select(account => account.Value).ToArray();
        return (await database.Accounts.Unscoped("whose directories are on the disk").Where(row => ids.Contains(row.Id)).Select(row => row.Id)
            .ToArrayAsync(cancellationToken)).Select(id => new AccountId(id)).ToHashSet();
    }

    public async Task<IReadOnlySet<Guid>> FindMessagesAsync(AccountId account, IReadOnlyCollection<Guid> candidates, CancellationToken cancellationToken)
    {
        var ids = candidates.ToArray();
        return await database.Messages.Unscoped("whose messages are on the disk").Where(row => row.AccountId == account.Value && ids.Contains(row.Id))
            .Select(row => row.Id).ToHashSetAsync(cancellationToken);
    }

    public async Task<IReadOnlySet<Guid>> FindAttachmentsAsync(AccountId account, IReadOnlyCollection<Guid> candidates, CancellationToken cancellationToken)
    {
        var ids = candidates.ToArray();
        return await database.DraftAttachments.Unscoped("whose uploads are on the disk").Where(row => row.AccountId == account.Value && ids.Contains(row.Id))
            .Select(row => row.Id).ToHashSetAsync(cancellationToken);
    }

    public async Task<IReadOnlySet<Guid>> FindOperationsAsync(IReadOnlyCollection<Guid> candidates, CancellationToken cancellationToken)
    {
        var ids = candidates.ToArray();
        return await database.SendOperations.Unscoped("which messages on the disk are still to be sent").Where(row => ids.Contains(row.Id))
            .Select(row => row.Id).ToHashSetAsync(cancellationToken);
    }
}
