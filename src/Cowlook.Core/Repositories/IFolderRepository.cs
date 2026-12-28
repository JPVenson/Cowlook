using Cowlook.Core.Identifiers;
using Cowlook.Core.Mail;

namespace Cowlook.Core.Repositories;

public interface IFolderRepository
{
    /// <summary>
    /// Lists the folders of the given accounts in display order: those with a role, then those the person has given a place, then the others
    /// by name, and shared ones at the end. The order counts among the folders of one parent. Accounts outside the scope yield nothing.
    /// </summary>
    Task<IReadOnlyList<FolderDto>> ListAsync(
        PrincipalScope scope, IReadOnlyCollection<AccountId> accountIds, CancellationToken cancellationToken);

    Task<FolderDto?> FindAsync(PrincipalScope scope, FolderId folderId, CancellationToken cancellationToken);

    /// <summary>
    /// Makes the folders those the server has listed. A folder that is gone loses its messages but keeps its id for the case
    /// that it comes back.
    /// </summary>
    /// <param name="change">The new counter value of the account.</param>
    Task ReplaceAllAsync(
        AccountScope scope, IReadOnlyList<ListedFolderDto> folders, long change, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Follows a folder that cowlook has renamed or moved at the server. Ids and messages stay, its place only below the same parent.</summary>
    Task RenameAsync(AccountScope scope, string oldPath, string newPath, char separator, CancellationToken cancellationToken);

    /// <summary>Remembers the order of the given folders, or forgets it.</summary>
    /// <param name="folderIds">In the order they shall have. Folders outside the scope are passed over.</param>
    /// <param name="change">The new counter value of the account.</param>
    Task SetOrderAsync(AccountScope scope, IReadOnlyList<FolderId> folderIds, bool isByHand, long change, CancellationToken cancellationToken);

    /// <param name="unread">Null counts the messages that are known.</param>
    Task UpdateCountsAsync(AccountScope scope, FolderId folderId, int? total, int? unread, long change, CancellationToken cancellationToken);
}
