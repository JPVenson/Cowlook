using Cowlook.Contracts;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Mail;
using Cowlook.Core.Repositories;
using Cowlook.Server.Services.Rules;
using Cowlook.Server.Services.Sync;
using Microsoft.Extensions.Caching.Memory;

namespace Cowlook.Server.Services.Mail;

internal sealed class FolderCommandService(IFolderRepository folders, IAccountRepository accounts, IMailboxEngine engine, FilterWatcher filters, IMemoryCache cache) : IFolderCommandService
{
    private const int ChunkSize = 500;

    /// <summary>So long the server knows which messages were unread before all of them were marked as read.</summary>
    private static readonly TimeSpan UndoTime = TimeSpan.FromHours(1);

    public async Task<FolderSummary> CreateAsync(PrincipalScope scope, FolderCreateRequest request, CancellationToken cancellationToken)
    {
        var account = (await accounts.ListAsync(scope, cancellationToken)).FirstOrDefault(account => account.Id.Value == request.AccountId)?.Scope
            ?? throw new ResourceNotFoundException("account");
        var parent = request.ParentId is { } parentId ? await FindAsync(scope, parentId, cancellationToken) : null;
        if (parent is not null && parent.AccountId != account.AccountId)
        {
            throw new ResourceNotFoundException("folder");
        }

        var path = await RunAsync(account, store => store.CreateFolderAsync(parent?.Path, request.Name, cancellationToken), cancellationToken);
        return await FindByPathAsync(scope, account, path, cancellationToken);
    }

    public async Task<FolderSummary> ChangeAsync(PrincipalScope scope, Guid id, FolderChangeRequest request, CancellationToken cancellationToken)
    {
        var folder = await FindAsync(scope, id, cancellationToken);
        RefuseRole(folder);
        var parent = request.ToTopLevel ? null
            : request.ParentId is { } parentId ? await FindAsync(scope, parentId, cancellationToken)
            : folder.ParentId is { } current ? await FindAsync(scope, current.Value, cancellationToken) : null;
        if (parent is not null && (parent.AccountId != folder.AccountId || parent.Path == folder.Path || parent.Path.StartsWith($"{folder.Path}/", StringComparison.Ordinal)))
        {
            throw new ResourceNotFoundException("folder");
        }

        var account = new AccountScope(scope.PrincipalId, folder.AccountId);
        if (parent?.Id == folder.ParentId && (request.Name ?? folder.Name) == folder.Name)
        {
            // Asked once more after a lost answer.
            return FolderService.ToSummary(folder);
        }

        return await FindByPathAsync(scope, account, await MoveAsync(account, folder, parent?.Path, request.Name ?? folder.Name, cancellationToken), cancellationToken);
    }

    public async Task DeleteAsync(PrincipalScope scope, Guid id, Guid? parentId, bool isPermanent, CancellationToken cancellationToken)
    {
        if (await folders.FindAsync(scope, new(id), cancellationToken) is not { } folder || folder.ParentId?.Value != parentId)
        {
            return;
        }

        RefuseRole(folder);
        var account = new AccountScope(scope.PrincipalId, folder.AccountId);
        var trash = (await folders.ListAsync(scope, [folder.AccountId], cancellationToken)).FirstOrDefault(other => other.Role == FolderRoles.Trash);
        if (isPermanent || trash is null || folder.Path.StartsWith($"{trash.Path}/", StringComparison.Ordinal))
        {
            await RunAsync(account, async store =>
            {
                await store.DeleteFolderAsync(folder.Path, cancellationToken);
                return folder.Path;
            }, cancellationToken);
            filters.NoteFoldersChanged(account);
            return;
        }

        var taken = (await folders.ListAsync(scope, [folder.AccountId], cancellationToken)).Where(other => other.ParentId == trash.Id).Select(other => other.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var name = Enumerable.Range(1, 1000).Select(number => number == 1 ? folder.Name : $"{folder.Name} ({number})").First(name => !taken.Contains(name));
        await MoveAsync(account, folder, trash.Path, name, cancellationToken);
    }

    public async Task<int> EmptyAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken)
    {
        var folder = await FindAsync(scope, id, cancellationToken);
        var trash = folder.Role is FolderRoles.Trash or FolderRoles.Junk ? null
            : (await folders.ListAsync(scope, [folder.AccountId], cancellationToken)).FirstOrDefault(other => other.Role == FolderRoles.Trash);
        return (await ForAllAsync(scope, folder, await ListUidsAsync(scope, folder, onlyUnread: false, cancellationToken), async (store, location) =>
        {
            if (trash is null)
            {
                await store.DeleteAsync(location, cancellationToken);
            }
            else
            {
                await store.MoveAsync(location, trash.Path, cancellationToken);
            }
        }, (repository, account, uids, change) => repository.RemoveAsync(account, folder.Id, uids, change, cancellationToken), cancellationToken)).Count;
    }

    public async Task<FolderActionResponse> MarkAllReadAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken)
    {
        var folder = await FindAsync(scope, id, cancellationToken);
        var unread = await MarkAsync(scope, folder, await ListUidsAsync(scope, folder, onlyUnread: true, cancellationToken), isSeen: true, cancellationToken);
        if (unread.Count == 0)
        {
            return new(0);
        }

        // They can be thousands, and only the mail server knows all of them. So they stay here, and the browser gets a name for them.
        var undoId = Guid.NewGuid();
        cache.Set(KeyOf(scope, folder, undoId), unread, UndoTime);
        return new(unread.Count, undoId);
    }

    public async Task<int> UndoMarkAllReadAsync(PrincipalScope scope, Guid id, Guid undoId, CancellationToken cancellationToken)
    {
        // It stays known, so that the request can be repeated after a lost answer.
        var folder = await FindAsync(scope, id, cancellationToken);
        return cache.TryGetValue(KeyOf(scope, folder, undoId), out IReadOnlyList<long>? unread)
            ? (await MarkAsync(scope, folder, unread!, isSeen: false, cancellationToken)).Count : throw new ResourceNotFoundException("undo");
    }

    /// <summary>The numbers of the messages mean nothing any more when the mail server has given out new ones.</summary>
    private static object KeyOf(PrincipalScope scope, FolderDto folder, Guid undoId) => (nameof(UndoMarkAllReadAsync), scope.PrincipalId, folder.Id, folder.Cursor?.UidValidity, undoId);

    private Task<IReadOnlyList<long>> MarkAsync(PrincipalScope scope, FolderDto folder, IReadOnlyList<long> messages, bool isSeen, CancellationToken cancellationToken)
    {
        var marks = new MarkChange(IsSeen: isSeen);
        return ForAllAsync(scope, folder, messages, (store, location) => store.ChangeMarksAsync(location, marks, cancellationToken),
            (repository, account, uids, change) => repository.ChangeMarksAsync(account, folder.Id, uids, marks, change, cancellationToken), cancellationToken);
    }

    private static void RefuseRole(FolderDto folder)
    {
        if (folder.Role is not null || folder.IsShared)
        {
            throw new BackEndRefusedException("This folder cannot be renamed, moved or deleted.");
        }
    }

    /// <summary>The server is asked, so that messages nobody has seen yet are included.</summary>
    private async Task<IReadOnlyList<long>> ListUidsAsync(PrincipalScope scope, FolderDto folder, bool onlyUnread, CancellationToken cancellationToken) => folder.Cursor is null ? []
        : await engine.RunAsync(new(scope.PrincipalId, folder.AccountId), JobPriority.Command, (store, _) => store.ListUidsAsync(folder.Path, onlyUnread, cancellationToken), cancellationToken);

    /// <returns>The same messages.</returns>
    private async Task<IReadOnlyList<long>> ForAllAsync(PrincipalScope scope, FolderDto folder, IReadOnlyList<long> uids, Func<IMailStore, RemoteLocation, Task> atServer,
        Func<IMessageRepository, AccountScope, IReadOnlyList<long>, long, Task> inStore, CancellationToken cancellationToken)
    {
        var account = new AccountScope(scope.PrincipalId, folder.AccountId);
        if (folder.Cursor is not { } cursor)
        {
            return [];
        }

        foreach (var chunk in uids.Chunk(ChunkSize))
        {
            await engine.RunAsync(account, JobPriority.Command, async (store, services) =>
            {
                await atServer(store, new(folder.Path, cursor.UidValidity, chunk));
                await MessageActionService.StoreAsync(services, account, [folder.Id],
                    change => inStore(services.GetRequiredService<IMessageRepository>(), account, chunk, change), cancellationToken);
                return true;
            }, cancellationToken);
        }

        engine.RequestSync(account);
        return uids;
    }

    private async Task<string> MoveAsync(AccountScope account, FolderDto folder, string? parentPath, string name, CancellationToken cancellationToken)
    {
        var moved = await engine.RunAsync(account, JobPriority.Command, async (store, services) =>
        {
            var path = await store.MoveFolderAsync(folder.Path, parentPath, name, cancellationToken);
            await using (var transaction = await services.GetRequiredService<IUnitOfWork>().BeginAsync(cancellationToken))
            {
                // Before the next list, which would otherwise see one folder gone and another one new.
                await services.GetRequiredService<IFolderRepository>().RenameAsync(account, folder.Path, path, '/', cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }

            await new FolderReader(account).ListAsync(store, services, cancellationToken);
            return path;
        }, cancellationToken);
        filters.NoteFoldersChanged(account);
        return moved;
    }

    private Task<string> RunAsync(AccountScope account, Func<IMailStore, Task<string>> work, CancellationToken cancellationToken) =>
        engine.RunAsync(account, JobPriority.Command, async (store, services) =>
        {
            var path = await work(store);
            await new FolderReader(account).ListAsync(store, services, cancellationToken);
            return path;
        }, cancellationToken);

    private async Task<FolderDto> FindAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken) =>
        await folders.FindAsync(scope, new(id), cancellationToken) ?? throw new ResourceNotFoundException("folder");

    private async Task<FolderSummary> FindByPathAsync(PrincipalScope scope, AccountScope account, string path, CancellationToken cancellationToken) =>
        FolderService.ToSummary((await folders.ListAsync(scope, [account.AccountId], cancellationToken)).FirstOrDefault(folder => folder.Path == path)
            ?? throw new ResourceNotFoundException("folder"));
}
