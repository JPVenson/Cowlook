using System.Linq.Expressions;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Mail;
using Cowlook.Core.Repositories;
using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cowlook.Persistence.Repositories;

internal sealed class FolderRepository(CowlookDbContext database) : IFolderRepository
{
    private static readonly Expression<Func<FolderEntity, FolderDto>> ToDto = row => new FolderDto(
        new FolderId(row.Id), new AccountId(row.AccountId), row.Name, row.ParentId == null ? null : new FolderId(row.ParentId.Value),
        row.Container!.Role, row.Total, row.Unread, row.IsSelectable, row.IsShared, row.Container!.RemoteKey,
        row.UidValidity == null ? null : new FolderCursor(row.UidValidity.Value, row.UidNext!.Value, row.HighestModSeq!.Value, row.CoveredFrom!.Value),
        row.ContentChange, row.SyncedToken, (FolderRights?)row.Rights, row.Container!.Position != null);

    public async Task<IReadOnlyList<FolderDto>> ListAsync(
        PrincipalScope scope, IReadOnlyCollection<AccountId> accountIds, CancellationToken cancellationToken)
    {
        var ids = accountIds.Select(id => id.Value).ToArray();
        return await InScope(scope).Where(row => ids.Contains(row.AccountId))
            .OrderByDescending(row => row.Container!.Account!.IsPrimary).ThenBy(row => row.Container!.Account!.SortOrder).ThenBy(row => row.Container!.Account!.CreatedAt).ThenBy(row => row.AccountId)
            .ThenBy(row => row.IsShared).ThenBy(row => row.Container!.Role == null)
            .ThenBy(row => row.Container!.Position == null).ThenBy(row => row.Container!.Position)
            .ThenBy(row => row.Container!.SortOrder).ThenBy(row => row.Name)
            .Select(ToDto).ToArrayAsync(cancellationToken);
    }

    public Task<FolderDto?> FindAsync(PrincipalScope scope, FolderId folderId, CancellationToken cancellationToken) =>
        InScope(scope).Where(row => row.Id == folderId.Value).Select(ToDto).SingleOrDefaultAsync(cancellationToken);

    public async Task ReplaceAllAsync(
        AccountScope scope, IReadOnlyList<ListedFolderDto> folders, long change, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var account = scope.AccountId.Value;
        var containers = await database.Containers
            .Where(row => row.AccountId == account && row.Account!.PrincipalId == scope.PrincipalId.Value && row.Kind == ContainerEntity.MailFolder)
            .AsTracking().ToDictionaryAsync(row => row.RemoteKey, StringComparer.Ordinal, cancellationToken);
        var rows = await Of(scope).AsTracking().ToDictionaryAsync(row => row.Id, cancellationToken);
        var listed = folders.ToDictionary(folder => folder.Path, StringComparer.Ordinal);

        // A role is unique, so whoever loses one gives it up before somebody else gets it.
        foreach (var container in containers.Values.Where(container => container.Role != listed.GetValueOrDefault(container.RemoteKey)?.Role))
        {
            container.Role = null;
        }

        foreach (var container in containers.Values.Where(container => !listed.ContainsKey(container.RemoteKey)))
        {
            container.MissingSince ??= now;
            if (rows.Remove(container.Id, out var gone))
            {
                database.Folders.Remove(gone);
            }
        }

        await database.SaveChangesAsync(cancellationToken);
        foreach (var folder in folders)
        {
            if (!containers.TryGetValue(folder.Path, out var container))
            {
                container = new()
                {
                    AccountId = account, Id = FolderId.New().Value, Kind = ContainerEntity.MailFolder, RemoteKey = folder.Path, CreatedAt = now
                };
                containers.Add(folder.Path, container);
                database.Containers.Add(container);
            }

            (container.Role, container.SortOrder, container.MissingSince) = (folder.Role, folder.SortOrder, null);
        }

        foreach (var folder in folders)
        {
            var id = containers[folder.Path].Id;
            if (!rows.TryGetValue(id, out var row))
            {
                database.Folders.Add(row = new() { AccountId = account, Id = id, Name = folder.Name, Total = folder.Total, Unread = folder.Unread });
                rows.Add(id, row);
            }

            // Where everything is known, the messages are counted. Between two listings that is the better number.
            var isCounted = row.CoveredFrom <= 1;
            (row.Name, row.IsSelectable, row.IsShared, row.Rights) = (folder.Name, folder.IsSelectable, folder.IsShared, (int?)folder.Rights);
            (row.Total, row.Unread) = isCounted ? (row.Total, row.Unread) : (folder.Total, folder.Unread);
            row.ParentId = folder.ParentPath is not null && containers.TryGetValue(folder.ParentPath, out var parent) && listed.ContainsKey(folder.ParentPath)
                ? parent.Id : null;
            if (database.Entry(row).State is EntityState.Modified or EntityState.Added || database.Entry(containers[folder.Path]).State != EntityState.Unchanged)
            {
                row.UpdatedChange = change;
            }
        }

        await database.SaveChangesAsync(cancellationToken);
    }

    public async Task RenameAsync(AccountScope scope, string oldPath, string newPath, char separator, CancellationToken cancellationToken)
    {
        var prefix = $"{oldPath}{separator}";
        var containers = await database.Containers
            .Where(row => row.AccountId == scope.AccountId.Value && row.Account!.PrincipalId == scope.PrincipalId.Value
                && row.Kind == ContainerEntity.MailFolder && (row.RemoteKey == oldPath || row.RemoteKey.StartsWith(prefix)))
            .AsTracking().ToArrayAsync(cancellationToken);
        foreach (var container in containers)
        {
            if (container.RemoteKey == oldPath && ParentOf(oldPath) != ParentOf(newPath))
            {
                container.Position = null;
            }

            container.RemoteKey = newPath + container.RemoteKey[oldPath.Length..];
        }

        string ParentOf(string path) => path[..Math.Max(path.LastIndexOf(separator), 0)];
    }

    public async Task SetOrderAsync(
        AccountScope scope, IReadOnlyList<FolderId> folderIds, bool isByHand, long change, CancellationToken cancellationToken)
    {
        var ids = folderIds.Select(id => id.Value).ToArray();
        var rows = await Of(scope).Where(row => ids.Contains(row.Id)).Include(row => row.Container).AsTracking().ToDictionaryAsync(row => row.Id, cancellationToken);
        foreach (var (index, id) in ids.Index())
        {
            if (rows.TryGetValue(id, out var row))
            {
                (row.Container!.Position, row.UpdatedChange) = (isByHand ? index + 1 : null, change);
            }
        }

        await database.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateCountsAsync(
        AccountScope scope, FolderId folderId, int? total, int? unread, long change, CancellationToken cancellationToken)
    {
        await database.SaveChangesAsync(cancellationToken);
        var row = await Of(scope).AsTracking().SingleOrDefaultAsync(row => row.Id == folderId.Value, cancellationToken);
        if (row is null)
        {
            return;
        }

        if (total is null || unread is null)
        {
            var known = await database.Messages
                .Where(message => message.AccountId == scope.AccountId.Value && message.FolderId == folderId.Value && !message.IsDeleted)
                .GroupBy(_ => 1).Select(group => new { Total = group.Count(), Unread = group.Count(message => !message.IsSeen) })
                .SingleOrDefaultAsync(cancellationToken);
            total ??= known?.Total ?? 0;
            unread ??= known?.Unread ?? 0;
        }

        if ((row.Total, row.Unread) != (total.Value, unread.Value))
        {
            (row.Total, row.Unread, row.UpdatedChange) = (total.Value, unread.Value, change);
        }
    }

    private IQueryable<FolderEntity> InScope(PrincipalScope scope) =>
        database.Folders.Where(row => row.Container!.Account!.PrincipalId == scope.PrincipalId.Value);

    private IQueryable<FolderEntity> Of(AccountScope scope) =>
        InScope(new(scope.PrincipalId)).Where(row => row.AccountId == scope.AccountId.Value);
}
