using Cowlook.Contracts;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Mail;
using Cowlook.Core.Repositories;

namespace Cowlook.Server.Services.Sync;

/// <summary>
/// Brings the store up to date, folder by folder (architecture/04, section 8). It is used by one job at a time and remembers
/// between them only what saves questions.
/// </summary>
internal sealed class FolderReader(AccountScope scope)
{
    private const int FirstPage = 50;
    private const int StepSize = 500;
    private static readonly TimeSpan NewMailAge = TimeSpan.FromMinutes(10);

    private readonly TroubleFinder _trouble = new();
    private readonly HashSet<string> _incomplete = new(StringComparer.Ordinal);
    private IReadOnlyList<RemoteFolder> _listed = [];
    private IReadOnlyList<FolderDto> _folders = [];
    private string? _address;

    /// <summary>Whether older messages wait to be fetched.</summary>
    public bool HasGaps => _incomplete.Count != 0;

    /// <summary>Older messages could not be read, and it is worth trying again at once.</summary>
    public bool IsLookingForTrouble => _trouble.IsNarrowing;

    /// <summary>Something was not as it was known, so everything is looked at again.</summary>
    public void Forget() => _listed = [];

    /// <returns>Paths of the folders that have changed since they were read last, the most important first.</returns>
    public async Task<IReadOnlyList<string>> ListAsync(IMailStore store, IServiceProvider services, CancellationToken cancellationToken)
    {
        var listed = await store.ListFoldersAsync(cancellationToken);
        var principal = new PrincipalScope(scope.PrincipalId);
        _address ??= (await services.GetRequiredService<IAccountRepository>().ListAsync(principal, cancellationToken)).Single(account => account.Id == scope.AccountId).Address;
        var resolved = FolderRoleResolver.Resolve(listed);
        if (_listed.Count == 0)
        {
            await RefreshAsync(services, cancellationToken);
        }

        if (!listed.SequenceEqual(_listed) && !IsKnown(resolved))
        {
            await using var transaction = await services.GetRequiredService<IUnitOfWork>().BeginAsync(cancellationToken);
            var change = await services.GetRequiredService<IChangeScopeRepository>().AdvanceAsync(scope, StateTypes.Folder, cancellationToken);
            foreach (var (old, renamed) in FindRenamed(listed))
            {
                await services.GetRequiredService<IFolderRepository>().RenameAsync(scope, old, renamed.Path, renamed.Separator, cancellationToken);
            }

            await services.GetRequiredService<IFolderRepository>().ReplaceAllAsync(
                scope, resolved, change, services.GetRequiredService<TimeProvider>().GetUtcNow(), cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            await PublishAsync(services, [StateTypes.Folder], null, null, cancellationToken);
        }

        _listed = listed;
        await RefreshAsync(services, cancellationToken);
        var tokens = listed.ToDictionary(folder => folder.Path, folder => folder.ChangeToken, StringComparer.Ordinal);
        return [.. _folders.Where(folder => folder.IsSelectable && IsFollowed(folder) && tokens.TryGetValue(folder.Path, out var token) && token != folder.SyncedToken)
            .Select(folder => folder.Path)];
    }

    /// <summary>Folders of others can be many and large, so they are read only from the moment somebody opens them.</summary>
    private static bool IsFollowed(FolderDto folder) => !folder.IsShared || folder.Cursor is not null;

    /// <summary>Reads what is new in a folder, step by step.</summary>
    public async Task ReadAsync(IMailStore store, IServiceProvider services, string path, CancellationToken cancellationToken)
    {
        if (_folders.FirstOrDefault(folder => folder.Path == path) is not { } folder)
        {
            return;
        }

        var token = _listed.FirstOrDefault(listed => listed.Path == path)?.ChangeToken;
        var isFirst = folder.Cursor is null;
        FolderStep step;
        do
        {
            var cursor = folder.Cursor;
            step = await _trouble.RunAsync(path, cursor is null ? FirstPage : StepSize, (size, isPassingOver) => store.ReadChangesAsync(path, cursor, size, cancellationToken, isPassingOver));

            // What is gone can only be found once all messages are known. Until then the folder is looked at again and again.
            var isOpen = step.HasMore || (!step.TellsRemovals && !step.Cursor.IsComplete);
            folder = await ApplyAsync(services, folder, step, isOpen ? null : token, isFirst, cancellationToken);
        }
        while (step.HasMore);
        await CompareAsync(store, services, folder, step, cancellationToken);
    }

    /// <summary>Reads the next older messages of a folder.</summary>
    /// <param name="folderId">Null for the most important folder that is not complete.</param>
    public async Task ReadOlderAsync(IMailStore store, IServiceProvider services, FolderId? folderId, CancellationToken cancellationToken)
    {
        var folder = _folders.FirstOrDefault(folder => folderId is null ? _incomplete.Contains(folder.Path) : folder.Id == folderId);
        if (folder is { Cursor: null, IsSelectable: true } && folderId is not null)
        {
            await ReadAsync(store, services, folder.Path, cancellationToken);
            return;
        }

        if (folder is not { Cursor: { IsComplete: false } cursor })
        {
            if (folderId is null)
            {
                _incomplete.Clear();
            }

            return;
        }

        var step = await _trouble.RunAsync(folder.Path, StepSize, (size, isPassingOver) => store.ReadOlderAsync(folder.Path, cursor, size, cancellationToken, isPassingOver));
        await ApplyAsync(services, folder, step, syncedToken: null, isFirst: true, cancellationToken, StateTypes.Older);
    }

    /// <summary>
    /// The number of messages has to agree at the end. If it does not, something was missed, and every known message is compared.
    /// </summary>
    private async Task CompareAsync(IMailStore store, IServiceProvider services, FolderDto folder, FolderStep last, CancellationToken cancellationToken)
    {
        if (folder.Cursor is not { IsComplete: true } cursor)
        {
            return;
        }

        var messages = services.GetRequiredService<IMessageRepository>();
        var known = await messages.ListMarksAsync(scope, folder.Id, cancellationToken);
        if (last.TellsMarks && known.Count + _trouble.CountUnreadable(folder.Path) == last.Total)
        {
            return;
        }


        var actual = (await store.ReadMarksAsync(folder.Path, cursor, cancellationToken)).ToDictionary(item => item.Uid);
        var missing = new Queue<long>(actual.Keys.Except(known.Select(item => item.Uid)).Where(uid => !_trouble.IsUnreadable(folder.Path, uid)).OrderDescending());
        var fetched = new List<RemoteMessage>();
        while (missing.Count != 0)
        {
            var found = await _trouble.RunAsync(folder.Path, StepSize, async (size, isPassingOver) =>
            {
                long[] uids = [.. missing.Take(size)];
                if (isPassingOver)
                {
                    _trouble.NoteUnreadable(folder.Path, uids[0]);
                }

                var read = isPassingOver ? [] : await store.ReadMessagesAsync(new(folder.Path, cursor.UidValidity, uids), withPreview: false, cancellationToken);
                for (var index = 0; index < uids.Length; index++)
                {
                    missing.Dequeue();
                }

                return read;
            });
            fetched.AddRange(found);
        }

        var step = new FolderStep(cursor, IsReset: false, fetched, [.. known.Where(item => actual.TryGetValue(item.Uid, out var now) && !IsSame(item.Marks, now.Marks)).Select(item => actual[item.Uid])],
            [.. known.Select(item => item.Uid).Where(uid => !actual.ContainsKey(uid))], actual.Count);
        if (step is { Messages.Count: 0, Marks.Count: 0, Removed.Count: 0 } && last.Total == step.Total)
        {
            return;
        }

        await ApplyAsync(services, folder, step, syncedToken: null, isFirst: true, cancellationToken);
    }

    private static bool IsSame(MessageMarks left, MessageMarks right) =>
        left with { Keywords = right.Keywords } == right && left.Keywords.ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(right.Keywords);

    private async Task<FolderDto> ApplyAsync(IServiceProvider services, FolderDto folder, FolderStep step, string? syncedToken, bool isFirst,
        CancellationToken cancellationToken, string stateType = StateTypes.Message)
    {
        AppliedStepDto applied;
        var hasContent = step.IsReset || step.Messages.Count != 0 || step.Marks.Count != 0 || step.Removed.Count != 0;
        await using (var transaction = await services.GetRequiredService<IUnitOfWork>().BeginAsync(cancellationToken))
        {
            var changes = services.GetRequiredService<IChangeScopeRepository>();
            var change = hasContent ? await changes.AdvanceAsync(scope, stateType, cancellationToken) : folder.ContentChange;
            applied = await services.GetRequiredService<IMessageRepository>().ApplyAsync(scope, folder.Id, step, _address!, syncedToken, change, cancellationToken);
            if (hasContent)
            {
                change = await changes.AdvanceAsync(scope, StateTypes.Folder, cancellationToken);
                await services.GetRequiredService<IFolderRepository>().UpdateCountsAsync(scope, folder.Id, step.Total,
                    step.Cursor.IsComplete ? null : _listed.FirstOrDefault(listed => listed.Path == folder.Path)?.Unread ?? folder.Unread, change, cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
        }

        if (hasContent)
        {
            var newMail = isFirst || folder.Role != FolderRoles.Inbox ? [] : await FindNewMailAsync(services, applied.Added, cancellationToken);
            await PublishAsync(services, stateType == StateTypes.Message ? [StateTypes.Message, StateTypes.Folder] : [StateTypes.Folder], folder.Id, newMail, cancellationToken);
        }

        await RefreshAsync(services, cancellationToken);
        return _folders.FirstOrDefault(known => known.Id == folder.Id) ?? folder;
    }

    /// <summary>
    /// Folders another program has renamed or moved. They keep their id, and with it favourites, rules and everything that was read.
    /// Only a clear case counts: one folder is gone, one is new, and both have the number nobody else has.
    /// </summary>
    private List<(string Old, RemoteFolder New)> FindRenamed(IReadOnlyList<RemoteFolder> listed)
    {
        var paths = listed.Select(folder => folder.Path).ToHashSet(StringComparer.Ordinal);
        var known = _folders.Select(folder => folder.Path).ToHashSet(StringComparer.Ordinal);
        var fresh = listed.Where(folder => folder is { UidValidity: not null, IsShared: false } && !known.Contains(folder.Path)).ToLookup(folder => folder.UidValidity);
        var renamed = new List<(string Old, RemoteFolder New)>();
        foreach (var gone in _folders.Where(folder => folder is { Cursor: not null, IsShared: false } && !paths.Contains(folder.Path)).OrderBy(folder => folder.Path.Length))
        {
            var isUnique = listed.Count(folder => folder.UidValidity == gone.Cursor!.UidValidity) == 1 && _folders.Count(folder => folder.Cursor?.UidValidity == gone.Cursor!.UidValidity) == 1;
            if (!isUnique || fresh[gone.Cursor!.UidValidity].ToArray() is not [var candidate])
            {
                continue;
            }

            // The folders below a renamed one move along with it.
            var path = renamed.Where(entry => gone.Path.StartsWith(entry.Old + entry.New.Separator, StringComparison.Ordinal)).Select(entry => entry.New.Path + gone.Path[entry.Old.Length..]).FirstOrDefault();
            if (path != candidate.Path)
            {
                renamed.Add((path ?? gone.Path, candidate));
            }
        }

        return renamed;
    }

    /// <summary>Whether the store has the folders exactly like this. Then no counter moves, and nobody reads anything again.</summary>
    private bool IsKnown(IReadOnlyList<ListedFolderDto> resolved)
    {
        var known = _folders.ToDictionary(folder => folder.Path, StringComparer.Ordinal);
        var paths = _folders.ToDictionary(folder => folder.Id, folder => folder.Path);
        return resolved.Count == known.Count && resolved.All(folder => known.TryGetValue(folder.Path, out var stored)
            && (folder.Name, folder.Role, folder.IsSelectable, folder.IsShared, folder.Rights) == (stored.Name, stored.Role, stored.IsSelectable, stored.IsShared, stored.Rights)
            && folder.ParentPath == (stored.ParentId is { } parent ? paths.GetValueOrDefault(parent) : null)
            && (stored.Cursor is { IsComplete: true } || (folder.Total, folder.Unread) == (stored.Total, stored.Unread)));
    }

    private async Task RefreshAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        _folders = await services.GetRequiredService<IFolderRepository>().ListAsync(new(scope.PrincipalId), [scope.AccountId], cancellationToken);
        _incomplete.Clear();
        _incomplete.UnionWith(_folders.Where(folder => folder.Cursor is { IsComplete: false }).Select(folder => folder.Path));
    }

    private async Task<IReadOnlyList<MessageId>> FindNewMailAsync(IServiceProvider services, IReadOnlyList<MessageId> added, CancellationToken cancellationToken)
    {
        if (added.Count == 0)
        {
            return [];
        }

        var limit = services.GetRequiredService<TimeProvider>().GetUtcNow() - NewMailAge;
        return [.. (await services.GetRequiredService<IMessageRepository>().ListAsync(new(scope.PrincipalId), added, cancellationToken))
            .Where(message => !message.IsSeen && message.ReceivedAt >= limit).Take(20).Select(message => message.Id)];
    }

    private Task PublishAsync(IServiceProvider services, string[] types, FolderId? folder, IReadOnlyList<MessageId>? newMail, CancellationToken cancellationToken) =>
        services.GetRequiredService<ChangePublisher>().PublishAsync(scope, types, folder is null ? null : [folder.Value], newMail, cancellationToken);
}
