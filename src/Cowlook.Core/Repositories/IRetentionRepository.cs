using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Repositories;

/// <summary>What the clean-up asks and removes (architecture/06, section 9). It works for everybody, so no request may use it.</summary>
public interface IRetentionRepository
{
    /// <summary>Accounts that have something in the cache although nobody uses them.</summary>
    /// <param name="signedInBefore">Whoever signed in later than that keeps the cache.</param>
    /// <param name="backEndId">The back end of the installation.</param>
    /// <param name="removedBefore">The same limit for accounts of any other back end, to which nobody can sign in any more.</param>
    Task<IReadOnlyList<AccountScope>> ListUnusedAsync(
        DateTimeOffset signedInBefore, IReadOnlyCollection<string> backEndIds, DateTimeOffset removedBefore, CancellationToken cancellationToken);

    /// <summary>
    /// Removes everything of the account that the mail server has as well, and makes every state token of it differ. Settings,
    /// drafts, identities and the ids of folders stay. It works in several transactions and can be repeated.
    /// </summary>
    /// <returns>How many messages were removed.</returns>
    Task<int> PurgeCacheAsync(AccountScope scope, CancellationToken cancellationToken);

    /// <summary>Folders the mail server has not listed since then.</summary>
    Task<int> DeleteMissingFoldersAsync(DateTimeOffset missingBefore, CancellationToken cancellationToken);

    /// <summary>Pictures no signature and no template shows. Whoever is still writing the text has until then to save it.</summary>
    Task<int> DeleteUnusedPicturesAsync(DateTimeOffset addedBefore, CancellationToken cancellationToken);

    /// <summary>False means that the store is new or not the one that belongs to the files on the disk.</summary>
    Task<bool> HasAccountsAsync(CancellationToken cancellationToken);

    /// <returns>Those of the accounts that exist.</returns>
    Task<IReadOnlySet<AccountId>> FindAccountsAsync(IReadOnlyCollection<AccountId> candidates, CancellationToken cancellationToken);

    /// <returns>Those of the messages that exist.</returns>
    Task<IReadOnlySet<Guid>> FindMessagesAsync(AccountId account, IReadOnlyCollection<Guid> candidates, CancellationToken cancellationToken);

    /// <returns>Those of the uploaded files that a draft names.</returns>
    Task<IReadOnlySet<Guid>> FindAttachmentsAsync(AccountId account, IReadOnlyCollection<Guid> candidates, CancellationToken cancellationToken);

    /// <returns>Those of the send operations that exist.</returns>
    Task<IReadOnlySet<Guid>> FindOperationsAsync(IReadOnlyCollection<Guid> candidates, CancellationToken cancellationToken);
}
