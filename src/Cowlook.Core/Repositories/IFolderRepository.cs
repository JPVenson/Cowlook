using Cowlook.Core.Identifiers;
using Cowlook.Core.Mail;

namespace Cowlook.Core.Repositories;

public interface IFolderRepository
{
    /// <summary>Lists the folders of the given accounts in display order. Accounts outside the scope yield nothing.</summary>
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

    /// <summary>Follows a folder that cowlook has renamed or moved at the server. Ids and messages stay.</summary>
    Task RenameAsync(AccountScope scope, string oldPath, string newPath, char separator, CancellationToken cancellationToken);

    /// <param name="unread">Null counts the messages that are known.</param>
    Task UpdateCountsAsync(AccountScope scope, FolderId folderId, int? total, int? unread, long change, CancellationToken cancellationToken);
}
