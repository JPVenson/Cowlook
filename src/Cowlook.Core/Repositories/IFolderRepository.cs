using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Repositories;

public interface IFolderRepository
{
    /// <summary>Lists the folders of the given accounts in display order. Accounts outside the scope yield nothing.</summary>
    Task<IReadOnlyList<FolderDto>> ListAsync(
        PrincipalScope scope, IReadOnlyCollection<AccountId> accountIds, CancellationToken cancellationToken);

    Task<FolderDto?> FindAsync(PrincipalScope scope, FolderId folderId, CancellationToken cancellationToken);

    void Add(AccountScope scope, NewFolderDto folder, long change);

    Task UpdateCountsAsync(AccountScope scope, IReadOnlyDictionary<FolderId, FolderCountsDto> counts, long change,
        CancellationToken cancellationToken);
}
