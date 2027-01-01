using Cowlook.Client.Core.Repositories;
using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <remarks>
/// One instance per tab. The list is a window on what the server has: pages are kept by position, and all of them are
/// dropped when an answer shows that the list has changed (architecture/05, section 3.7).
/// </remarks>
public sealed class MailService : IMailService
{
    private const int PageSize = 100;

    /// <summary>What the server takes in one request.</summary>
    private const int MaxSearchedFolders = 200;
    private const int MaxBatch = 1000;
    private const int SweepPage = 200;
    private const int MaxSwept = 20_000;
    private const long MaxImport = 50 * 1024 * 1024;

    private readonly IMailRepository _repository;
    private readonly ClientSession _session;
    private readonly TimeZoneInfo _zone;
    private readonly Dictionary<int, MessageRow> _rows = [];
    private readonly Dictionary<int, Task<bool>> _pages = [];

    /// <summary>What the same list said before it was read again.</summary>
    private readonly Dictionary<Guid, MessageRow> _former = [];
    private readonly HashSet<string> _closedGroups = [];

    /// <summary>Conversations that show their messages in the list. They are read again when the list was.</summary>
    private readonly Dictionary<Guid, IReadOnlyList<MessageSummary>> _conversations = [];
    private readonly HashSet<Guid> _outdatedConversations = [];
    private IReadOnlyList<MessageGroup> _groups = [];
    private string? _queryState;
    private bool _wasBodySearched;
    private int _generation;

    /// <summary>The steps that take the last command back.</summary>
    private Func<Task>[] _undo = [];
    private bool _wantsConversations = true;

    public MailService(IMailRepository repository, ClientSession session, TimeProvider clock)
    {
        (_repository, _session, _zone) = (repository, session, clock.LocalTimeZone);
        session.Ended += Clear;
    }

    public event Action? Changed;
    public event Action? ListChanged;

    public IReadOnlyList<FolderSummary> Folders { get; private set; } = [];
    public FolderSummary? Folder { get; private set; }
    public IReadOnlyList<Guid> SearchedFolders =>
        [.. Folders.Where(folder => folder.IsSelectable && folder.Role is not ("junk" or "trash")).Select(folder => folder.Id).Take(MaxSearchedFolders)];
    public ListView View { get; private set; } = new();

    /// <summary>What the list shows, by its folders.</summary>
    private IReadOnlyList<Guid> ShownFolders => View switch
    {
        { IsSearch: true, IsEverywhere: true } => SearchedFolders,
        { IsAllInboxes: true } => [.. Folders.Where(folder => folder is { Role: "inbox", IsSelectable: true }).Select(folder => folder.Id)],
        { IsSearch: true, WithSubfolders: true } when Folder is { } folder => [.. FolderOrder.Within(Folders, folder.Id).Take(MaxSearchedFolders)],
        _ => Folder is { } folder ? [folder.Id] : []
    };
    public bool HasConversations => _wantsConversations && !IsAcrossFolders;
    public int? Total { get; private set; }
    public bool IsComplete { get; private set; } = true;
    public bool IsAcrossFolders => View is { IsAllInboxes: true } or { IsSearch: true, IsEverywhere: true } or { IsSearch: true, WithSubfolders: true };
    public bool IsSearchingBodies => View.IsInBody && _queryState is null;
    public bool HasBodySearchFailed => View.IsInBody && _queryState is not null && !_wasBodySearched;
    public bool IsApplyingAction { get; private set; }
    public (int Done, int Total)? Progress { get; private set; }
    public bool HasReadError { get; private set; }
    public bool HasWriteError { get; private set; }
    public bool IsRefused { get; private set; }
    public bool CanUndo => _undo.Length != 0;
    public IReadOnlyList<MessageRow> LoadedRows => [.. _rows.OrderBy(entry => entry.Key).Select(entry => entry.Value)];

    public Task OpenAsync(IReadOnlyList<FolderSummary> folders)
    {
        Folders = folders;
        Folder = folders.FirstOrDefault(folder => folder.Role == "inbox") ?? folders.FirstOrDefault(folder => folder.IsSelectable);
        return StartListAsync(new());
    }

    public Task SelectFolderAsync(Guid folderId)
    {
        Folder = Folders.FirstOrDefault(folder => folder.Id == folderId) ?? Folder;
        return StartListAsync(new());
    }

    public Task ShowAsync(ListView view, Guid? folderId = null)
    {
        Folder = Folders.FirstOrDefault(folder => folder.Id == folderId) ?? Folder;
        return StartListAsync(view);
    }

    public void ExtendSearch()
    {
        if (View is { IsSearch: true, IsInBody: false } && View.ToFilter()?.Text is not null)
        {
            // The rows stay until the answer is there. It has at least the same ones.
            View = View with { IsInBody = true };
            Reload();
        }
    }

    public void StopSearch()
    {
        if (IsSearchingBodies)
        {
            View = View with { IsInBody = false };
            Reload();
        }
    }

    public Task SetConversationsAsync(bool isOn)
    {
        _wantsConversations = isOn;
        return StartListAsync(View);
    }

    public async Task<(IReadOnlyList<ListEntry> Entries, int Total)> ReadAsync(int start, int count, CancellationToken cancellationToken)
    {
        while (true)
        {
            var generation = _generation;
            var layout = CreateLayout();
            var entries = layout.Lay(start, count);
            var missing = entries.Where(entry => entry.GroupKey is null && !_rows.ContainsKey(entry.Position)).Select(entry => entry.Position / PageSize).Distinct().ToArray();
            if (_queryState is not null && missing.Length == 0)
            {
                return ([.. entries.Select(entry => entry.GroupKey is null ? entry with { Row = _rows[entry.Position] } : entry)], layout.Count);
            }

            var answers = await Task.WhenAll((missing.Length == 0 ? [0] : missing).Select(page => ReadPageAsync(page * PageSize)));
            cancellationToken.ThrowIfCancellationRequested();
            if (answers.Contains(false) && generation == _generation)
            {
                return ([], 0);
            }
        }
    }

    public async Task<int> CountSinceAsync(DateTimeOffset time, IReadOnlySet<Guid> known)
    {
        if (Folder is null || View.IsSearch)
        {
            return 0;
        }

        try
        {
            // The oldest first, so that those of the same second are on the page.
            var window = await _repository.QueryAsync(new(new(ShownFolders), (View.ToFilter() ?? new()) with { After = time }, new("receivedAt", false), HasConversations, Limit: PageSize),
                _session.Lifetime);
            return window.Total - window.Items.Count(row => known.Contains(row.Message.Id));
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            _session.EndIfRefused(exception);
            return 0;
        }
    }

    public async Task<IReadOnlyList<MessageSummary>> FindMessagesAsync(IReadOnlyList<Guid> ids)
    {
        try
        {
            return await _repository.ListAsync(ids, _session.Lifetime);
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            _session.EndIfRefused(exception);
            return [];
        }
    }

    public MessageRow? FindRow(Guid rowId) => _rows.Values.FirstOrDefault(row => row.RowId == rowId) ?? _former.GetValueOrDefault(rowId);

    public MessageRow? FindNeighbour(Guid rowId, int offset)
    {
        var layout = CreateLayout();
        foreach (var (position, row) in _rows)
        {
            if (row.RowId == rowId)
            {
                var next = position + offset;
                while (_rows.ContainsKey(next) && !layout.IsShown(next))
                {
                    next += offset;
                }

                return _rows.GetValueOrDefault(next);
            }
        }

        return null;
    }

    public bool IsGroupOpen(string key) => !_closedGroups.Contains(key);

    public void ToggleGroup(string key)
    {
        if (!_closedGroups.Remove(key))
        {
            _closedGroups.Add(key);
        }

        ListChanged?.Invoke();
    }

    public bool IsConversationOpen(Guid rowId) => _conversations.ContainsKey(rowId);

    public Task ToggleConversationAsync(Guid rowId)
    {
        if (!_conversations.Remove(rowId))
        {
            return ReadConversationAsync(rowId);
        }

        ListChanged?.Invoke();
        return Task.CompletedTask;
    }

    public Task ApplyAsync(IReadOnlyCollection<Guid> rowIds, MessageAction action, bool isByItself = false)
    {
        if (rowIds.Count == 0 || Folder is not { } folder)
        {
            return Task.CompletedTask;
        }

        Mark([.. rowIds], action);
        if (IsAcrossFolders)
        {
            return ApplyToMessagesAsync([.. rowIds.Select(FindRow).OfType<MessageRow>().Select(row => row.Message)], action);
        }

        return ApplyAsync(HasConversations
            ? new(new(ThreadIds: [.. rowIds], SourceFolderId: folder.Id), action)
            : new(new(MessageIds: [.. rowIds], SourceFolderId: folder.Id), action), isByItself);
    }

    public async Task ApplyAllAsync(IReadOnlyCollection<Guid> rowIds, IReadOnlyList<MessageAction> actions)
    {
        // The rows can be gone from the screen after the first action.
        var messages = IsAcrossFolders ? rowIds.Select(FindRow).OfType<MessageRow>().Select(row => row.Message).ToArray() : [];
        var undo = new List<Func<Task>>();
        foreach (var action in actions)
        {
            _undo = [];
            await (IsAcrossFolders ? ApplyToMessagesAsync(messages, action) : ApplyAsync(rowIds, action));

            // The last change is taken back first.
            undo.InsertRange(0, _undo);
            if (HasWriteError || IsRefused)
            {
                break;
            }
        }

        _undo = [.. undo];
        Changed?.Invoke();
    }

    public async Task ApplyToListAsync(MessageAction action, IReadOnlyCollection<Guid> except, DateTimeOffset until)
    {
        if (Folder is not { } folder)
        {
            return;
        }

        if (!IsAcrossFolders && Refuses(folder.Id, action, isByItself: false))
        {
            return;
        }

        var filter = View.ToFilter() ?? new();
        var list = new MessageListTarget(new(ShownFolders), filter with { Before = filter.Before < until ? filter.Before : until },
            HasConversations, except.Count == 0 ? null : [.. except]);
        (IsApplyingAction, HasWriteError, _undo) = (true, false, []);
        Changed?.Invoke();
        try
        {
            for (int done = 0, remaining = 1; remaining > 0;)
            {
                var answer = await _repository.ApplyAsync(new(new(List: list), action), _session.Lifetime);
                (done, remaining) = (done + answer.Done, answer.Done == 0 ? 0 : answer.Remaining);
                Progress = (done, done + remaining);
                Changed?.Invoke();
            }
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            HasWriteError = !_session.Lifetime.IsCancellationRequested;
            _session.EndIfRefused(exception);
        }
        finally
        {
            (IsApplyingAction, Progress) = (false, null);
            Reload();
            Changed?.Invoke();
        }
    }

    public async Task ApplyToMessagesAsync(IReadOnlyCollection<MessageSummary> messages, MessageAction action, bool isByItself = false)
    {
        var (undo, before) = (new List<Func<Task>>(), _undo);
        foreach (var group in messages.GroupBy(message => message.FolderId))
        {
            await ApplyAsync(new MessageBatchRequest(new(MessageIds: [.. group.Select(message => message.Id)], SourceFolderId: group.Key), action));
            undo.AddRange(_undo);
        }

        _undo = isByItself ? before : [.. undo];
        Changed?.Invoke();
    }

    public async Task<int> SweepAsync(string address, MessageAction action, bool keepsLatest, DateTimeOffset? olderThan, Guid? folderId = null)
    {
        if ((folderId is null ? Folder : Folders.FirstOrDefault(other => other.Id == folderId)) is not { } folder)
        {
            return 0;
        }

        return await SweepAsync([folder.Id], address, action, keepsLatest, olderThan);
    }

    public Task<int> DeleteAllFromAsync(string address, Guid accountId) => SweepAsync(
        [.. Folders.Where(folder => folder.AccountId == accountId && folder is { IsShared: false, IsSelectable: true } && folder.Role is not ("trash" or "junk" or "sent" or "drafts")).Select(folder => folder.Id)],
        address, new("delete"), keepsLatest: false, olderThan: null);

    private async Task<int> SweepAsync(IReadOnlyList<Guid> folderIds, string address, MessageAction action, bool keepsLatest, DateTimeOffset? olderThan)
    {
        var found = new List<MessageSummary>();
        try
        {
            for (int position = 0, total = 1; position < total && found.Count < MaxSwept; position += SweepPage)
            {
                var window = await _repository.QueryAsync(new(new(folderIds), new(From: address, Before: olderThan), Position: position, Limit: SweepPage), _session.Lifetime);

                // The filter looks for a part of the address, so somebody with a longer one would be hit as well.
                found.AddRange(window.Items.Select(row => row.Message).Where(message => message.From?.Address.Equals(address, StringComparison.OrdinalIgnoreCase) == true));
                total = window.Total;
            }
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            HasWriteError = !_session.Lifetime.IsCancellationRequested;
            _session.EndIfRefused(exception);
            Changed?.Invoke();
            return 0;
        }

        var swept = found.OrderByDescending(message => message.ReceivedAt).Skip(keepsLatest ? 1 : 0).ToArray();
        var undo = new List<Func<Task>>();
        foreach (var (folderId, chunk) in swept.GroupBy(message => message.FolderId).SelectMany(group => group.Chunk(MaxBatch).Select(chunk => (group.Key, chunk))))
        {
            await ApplyAsync(new MessageBatchRequest(new(MessageIds: [.. chunk.Select(message => message.Id)], SourceFolderId: folderId), action));
            undo.AddRange(_undo);
        }

        _undo = [.. undo];
        Changed?.Invoke();
        return swept.Length;
    }

    public async Task UndoAsync()
    {
        var steps = _undo;
        _undo = [];
        foreach (var step in steps)
        {
            await step();
        }

        _undo = [];
        Changed?.Invoke();
    }

    public async Task RefreshFoldersAsync()
    {
        try
        {
            Folders = await _repository.ListFoldersAsync(_session.Lifetime);
            var isNew = Folder is null;
            Folder = Folders.FirstOrDefault(folder => folder.Id == Folder?.Id) ?? Folders.FirstOrDefault(folder => folder.Role == "inbox");
            if (isNew && Folder is not null)
            {
                await StartListAsync(View);
            }

            Changed?.Invoke();
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            // The old list is still useful. The next change asks again.
            _session.EndIfRefused(exception);
        }
    }

    public void NoteMessagesChanged(IReadOnlyList<Guid>? folderIds)
    {
        if (Folder is { } folder && (folderIds is null || IsAcrossFolders || folderIds.Contains(folder.Id)))
        {
            Reload();
        }
    }

    public async Task<Guid?> CreateFolderAsync(Guid? parentId, string name, Guid? accountId = null)
    {
        Guid? id = null;
        await RunAsync(async cancellationToken =>
        {
            var account = Folders.FirstOrDefault(folder => folder.Id == parentId)?.AccountId ?? accountId ?? Folder?.AccountId ?? Folders[0].AccountId;
            id = (await _repository.CreateFolderAsync(new(account, parentId, name), cancellationToken)).Id;
        });
        return id;
    }

    public Task ChangeFolderAsync(Guid folderId, FolderChangeRequest change) =>
        RunAsync(cancellationToken => _repository.ChangeFolderAsync(folderId, change, cancellationToken));

    public async Task PlaceFolderAsync(Guid folderId, int index)
    {
        var before = Folders;
        if (FolderOrder.Place(before, folderId, index) is not { } arranged)
        {
            return;
        }

        Folders = arranged;
        await RunAsync(cancellationToken => _repository.ArrangeFoldersAsync(new(LevelOf(folderId)), cancellationToken));
        if (HasWriteError && ReferenceEquals(Folders, arranged))
        {
            Folders = before;
            Changed?.Invoke();
        }
    }

    public Task SortFoldersByNameAsync(Guid folderId) =>
        LevelOf(folderId) is { Count: > 0 } level ? RunAsync(cancellationToken => _repository.ArrangeFoldersAsync(new(level, IsByName: true), cancellationToken)) : Task.CompletedTask;

    private IReadOnlyList<Guid> LevelOf(Guid folderId) =>
        Folders.FirstOrDefault(folder => folder.Id == folderId) is { } folder ? [.. FolderOrder.LevelOf(Folders, folder).Take(FolderArrangeRequest.Most).Select(other => other.Id)] : [];

    public Task DeleteFolderAsync(Guid folderId) => RunAsync(cancellationToken => _repository.DeleteFolderAsync(folderId, Folders.FirstOrDefault(folder => folder.Id == folderId)?.ParentId, cancellationToken));

    public async Task<MailboxStorage?> GetStorageAsync(Guid accountId)
    {
        try
        {
            return await _repository.GetStorageAsync(accountId, _session.Lifetime);
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            _session.EndIfRefused(exception);
            return null;
        }
    }

    public async Task<ImportOutcome> ImportAsync(Guid folderId, IReadOnlyList<LocalFile> files, Action<ImportProgress> progressed)
    {
        var outcome = await FileImport.RunAsync(_session, files, (file, start) => _repository.ImportAsync(folderId, file, start, _session.Lifetime), progressed, ProblemCodes.NoMessages, "offline", MaxImport);
        await RefreshFoldersAsync();
        return outcome;
    }

    public string GetExportAddress(Guid folderId) => _repository.GetExportAddress(folderId);

    public async Task<string> CheckExportAsync(Guid folderId)
    {
        try
        {
            return (await _repository.CheckExportAsync(folderId, _session.Lifetime)).State;
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            _session.EndIfRefused(exception);
            return "failed";
        }
    }

    public Task EmptyFolderAsync(Guid folderId) => RunAsync(cancellationToken => _repository.EmptyFolderAsync(folderId, cancellationToken));

    public Task RecoverAsync() => HasReadError ? ShowAsync(View) : Task.CompletedTask;

    public Task SynchroniseAsync() => RunAsync(cancellationToken =>
        Task.WhenAll(Folders.Select(folder => folder.AccountId).Distinct().Select(account => _repository.SynchroniseAsync(account, cancellationToken))));

    public async Task MarkFolderReadAsync(Guid folderId)
    {
        Guid? undoId = null;
        await RunAsync(async cancellationToken => undoId = (await _repository.MarkFolderReadAsync(folderId, cancellationToken)).UndoId);
        if (undoId is { } id)
        {
            _undo = [() => RunAsync(cancellationToken => _repository.UndoMarkFolderReadAsync(folderId, id, cancellationToken))];
            Changed?.Invoke();
        }
    }

    private Task StartListAsync(ListView view)
    {
        View = view;
        Reset();
        _former.Clear();
        _conversations.Clear();
        Total = null;
        IsComplete = true;
        HasReadError = false;
        ListChanged?.Invoke();
        return Folder is null ? Task.CompletedTask : ReadPageAsync(0);
    }

    /// <summary>Drops the pages but keeps the number of lines, so that the scroll bar does not jump.</summary>
    private void Reload()
    {
        Reset();
        ListChanged?.Invoke();
    }

    private void Reset()
    {
        foreach (var row in _rows.Values)
        {
            _former[row.RowId] = row;
        }

        _generation++;
        _pages.Clear();
        _rows.Clear();
        _queryState = null;
        _outdatedConversations.UnionWith(_conversations.Keys);
    }

    private ListLayout CreateLayout() => new(Total ?? 0, _groups, _closedGroups,
        _conversations.Count == 0 ? new() : _rows.Where(entry => _conversations.ContainsKey(entry.Value.RowId)).ToDictionary(entry => entry.Key, entry => _conversations[entry.Value.RowId]));

    /// <summary>Newest first, as the list is. A conversation that is gone or of which one message is left is closed.</summary>
    /// <param name="isOpen">It is only read again. If somebody closes it meanwhile, it stays closed.</param>
    private async Task ReadConversationAsync(Guid rowId, bool isOpen = false)
    {
        _outdatedConversations.Remove(rowId);
        try
        {
            var messages = (await _repository.GetThreadAsync(rowId, _session.Lifetime)).Messages;
            if (isOpen && !_conversations.ContainsKey(rowId))
            {
                return;
            }

            if (messages.Count > 1)
            {
                _conversations[rowId] = [.. messages.Reverse()];
            }
            else
            {
                _conversations.Remove(rowId);
            }
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            _conversations.Remove(rowId);
            _session.EndIfRefused(exception);
        }

        ListChanged?.Invoke();
    }

    private Task<bool> ReadPageAsync(int position)
    {
        if (_pages.TryGetValue(position, out var running))
        {
            return running;
        }

        // Not remembered if it has already failed when it returns.
        var page = QueryAsync(position);
        if (!page.IsCompleted || page.Result)
        {
            _pages[position] = page;
        }

        return page;
    }

    /// <returns>False if the page could not be read.</returns>
    private async Task<bool> QueryAsync(int position)
    {
        var generation = _generation;
        if (Folder is not { } folder)
        {
            return false;
        }

        try
        {
            var window = await _repository.QueryAsync(new(new(ShownFolders), View.ToFilter(), new(View.SortBy, View.IsDescending), HasConversations,
                View.SortBy switch { "receivedAt" => "date", "subject" => "none", _ => "value" }, _zone.Id, Position: position, Limit: PageSize), _session.Lifetime);
            if (generation != _generation)
            {
                return true;
            }

            if (_queryState is not null && _queryState != window.QueryState)
            {
                // The list has changed between two pages. What was read before does not fit any more.
                Reset();
            }

            (_queryState, Total, IsComplete, HasReadError) = (window.QueryState, window.Total, window.IsComplete, false);
            _wasBodySearched = window.WasBodySearched;
            _groups = window.Groups ?? [];
            foreach (var (index, row) in window.Items.Index())
            {
                _rows[window.Position + index] = row;
                if (_outdatedConversations.Contains(row.RowId))
                {
                    _ = ReadConversationAsync(row.RowId, isOpen: true);
                }
            }

            Changed?.Invoke();
            return true;
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            if (generation == _generation)
            {
                HasReadError = !_session.Lifetime.IsCancellationRequested;
                _pages.Remove(position);
                _session.EndIfRefused(exception);
                Changed?.Invoke();
            }

            return false;
        }
    }

    /// <summary>Shows a change of marks before the server has confirmed it.</summary>
    private void Mark(HashSet<Guid> rowIds, MessageAction action)
    {
        if (action.Type is not ("setRead" or "setFlagged"))
        {
            return;
        }

        var value = action.Value ?? true;
        foreach (var (position, row) in _rows.Where(entry => rowIds.Contains(entry.Value.RowId)).ToArray())
        {
            _rows[position] = action.Type == "setRead"
                ? row with { Message = row.Message with { IsUnread = !value }, Thread = row.Thread is { } thread ? thread with { UnreadCount = value ? 0 : Math.Max(1, thread.UnreadCount) } : null }
                : row with { Message = row.Message with { IsFlagged = value }, Thread = row.Thread is { } other ? other with { IsFlagged = value } : null };
        }

        ListChanged?.Invoke();
    }

    /// <summary>The server would refuse it as well, but could not say why.</summary>
    private bool Refuses(Guid? folderId, MessageAction action, bool isByItself)
    {
        var isRefused = Folders.Any(folder => (folder.Id == folderId && !folder.Allows(action)) || (folder.Id == action.FolderId && !folder.CanInsert));
        if (!isByItself)
        {
            IsRefused = isRefused;
            Changed?.Invoke();
        }

        return isRefused;
    }

    private async Task ApplyAsync(MessageBatchRequest request, bool isByItself = false)
    {
        if (Refuses(request.Target.SourceFolderId, request.Action, isByItself))
        {
            HasWriteError = false;
            return;
        }

        (IsApplyingAction, HasWriteError) = (true, false);
        Changed?.Invoke();
        try
        {
            var answer = await _repository.ApplyAsync(request, _session.Lifetime);
            var results = answer.Results.ToList();
            while (answer is { Remaining: > 0, Results.Count: > 0 })
            {
                // Into another mailbox every message goes by itself, and that takes several requests. What has moved is not in the folder any more.
                Progress = (results.Count, results.Count + answer.Remaining);
                Changed?.Invoke();
                answer = await _repository.ApplyAsync(request, _session.Lifetime);
                results.AddRange(answer.Results);
            }

            _undo = isByItself ? _undo : CreateUndo(request, answer with { Results = results });
            HasWriteError = answer.Remaining > 0;
            Reload();
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            HasWriteError = !_session.Lifetime.IsCancellationRequested;
            _session.EndIfRefused(exception);
            Reload();
        }
        finally
        {
            (IsApplyingAction, Progress) = (false, null);
            Changed?.Invoke();
        }
    }

    private Func<Task>[] CreateUndo(MessageBatchRequest request, MessageBatchResponse answer) => [.. ListUndo(request, answer).Select(step => (Func<Task>)(() => ApplyAsync(step)))];

    private static MessageBatchRequest[] ListUndo(MessageBatchRequest request, MessageBatchResponse answer) => request.Action.Type switch
    {
        "setRead" or "setFlagged" or "setPinned" or "categorize" when answer.Results.Count != 0 =>
            [new(new(MessageIds: [.. answer.Results.Select(result => result.Id)]), request.Action with { Value = !(request.Action.Value ?? true) })],
        "copy" => [],
        _ => [.. answer.Results.Where(result => result.FolderId is not null && result.FolderId != result.PreviousFolderId)
            .GroupBy(result => (Now: result.FolderId!.Value, result.PreviousFolderId))
            .Select(group => new MessageBatchRequest(new(MessageIds: [.. group.Select(result => result.Id)], SourceFolderId: group.Key.Now),
                new("move", FolderId: group.Key.PreviousFolderId)))]
    };

    private async Task RunAsync(Func<CancellationToken, Task> work)
    {
        (IsApplyingAction, HasWriteError) = (true, false);
        Changed?.Invoke();
        try
        {
            await work(_session.Lifetime);
            await RefreshFoldersAsync();
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            HasWriteError = !_session.Lifetime.IsCancellationRequested;
            _session.EndIfRefused(exception);
        }
        finally
        {
            IsApplyingAction = false;
            Changed?.Invoke();
        }
    }

    private void Clear()
    {
        Reset();
        _former.Clear();
        _conversations.Clear();
        _outdatedConversations.Clear();
        _closedGroups.Clear();
        (Folders, Folder, Total, _groups, _undo) = ([], null, null, [], []);
    }
}
