using System.Linq.Expressions;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cowlook.Persistence.Repositories;

internal sealed class FolderRepository(CowlookDbContext database) : IFolderRepository
{
    private static readonly Expression<Func<FolderEntity, FolderDto>> ToDto = row => new FolderDto(
        new FolderId(row.Id), new AccountId(row.AccountId), row.Name,
        row.ParentId == null ? null : new FolderId(row.ParentId.Value),
        row.Container!.Role, row.Total, row.Unread, row.IsSelectable);

    public async Task<IReadOnlyList<FolderDto>> ListAsync(
        PrincipalScope scope, IReadOnlyCollection<AccountId> accountIds, CancellationToken cancellationToken)
    {
        var ids = accountIds.Select(id => id.Value).ToArray();
        return await InScope(scope).Where(row => ids.Contains(row.AccountId))
            .OrderBy(row => row.Container!.Account!.SortOrder).ThenBy(row => row.AccountId)
            .ThenBy(row => row.Container!.SortOrder).ThenBy(row => row.Name)
            .Select(ToDto).ToArrayAsync(cancellationToken);
    }

    public Task<FolderDto?> FindAsync(PrincipalScope scope, FolderId folderId, CancellationToken cancellationToken) =>
        InScope(scope).Where(row => row.Id == folderId.Value).Select(ToDto).SingleOrDefaultAsync(cancellationToken);

    public void Add(AccountScope scope, NewFolderDto folder, long change) => database.Folders.Add(new FolderEntity
    {
        AccountId = scope.AccountId.Value,
        Id = folder.Id.Value,
        Name = folder.Name,
        Total = folder.Counts.Total,
        Unread = folder.Counts.Unread,
        UpdatedChange = change,
        Container = new ContainerEntity
        {
            AccountId = scope.AccountId.Value,
            Id = folder.Id.Value,
            Kind = ContainerEntity.MailFolder,
            RemoteKey = folder.RemoteKey,
            Role = folder.Role,
            SortOrder = folder.SortOrder,
            CreatedAt = folder.CreatedAt
        }
    });

    public async Task UpdateCountsAsync(AccountScope scope, IReadOnlyDictionary<FolderId, FolderCountsDto> counts,
        long change, CancellationToken cancellationToken)
    {
        var ids = counts.Keys.Select(id => id.Value).ToArray();
        var rows = await InScope(new(scope.PrincipalId))
            .Where(row => row.AccountId == scope.AccountId.Value && ids.Contains(row.Id))
            .AsTracking().ToArrayAsync(cancellationToken);
        foreach (var row in rows)
        {
            (row.Total, row.Unread) = counts[new(row.Id)];
            row.UpdatedChange = change;
        }
    }

    private IQueryable<FolderEntity> InScope(PrincipalScope scope) =>
        database.Folders.Where(row => row.Container!.Account!.PrincipalId == scope.PrincipalId.Value);
}
