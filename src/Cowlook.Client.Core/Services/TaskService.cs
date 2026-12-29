using System.Net;
using Cowlook.Client.Core.Repositories;
using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <remarks>
/// What the server has said and what is still on its way to it are kept apart. The screen shows the first with the second laid
/// over it. So a change is visible at once, an answer in between cannot hide it, and one that fails is gone by itself.
/// </remarks>
public sealed class TaskService : ITaskService
{
    private const int FirstRows = 200;
    private const int LongestPage = 500;

    /// <summary>The server counts by the minute. Twelve of these pauses are longer than that.</summary>
    private const int MostPauses = 12;
    private static readonly TimeSpan Pause = TimeSpan.FromSeconds(6);

    private readonly ITaskRepository _repository;
    private readonly ClientSession _session;
    private readonly TimeProvider _clock;
    private readonly List<PendingChange> _pending = [];
    private readonly Dictionary<Guid, Task> _queues = [];
    private readonly Dictionary<TaskPlace, TaskSort> _sorts = [];
    private readonly Dictionary<Guid, Func<TaskListSummary?, TaskListSummary?>> _listChanges = [];

    /// <summary>Lists made here. The server calls them unread until it compares them for the first time, but they are known to be empty.</summary>
    private readonly HashSet<Guid> _made = [];

    /// <summary>Lists the server is still making. It does not know them yet, which must not look as if they were deleted.</summary>
    private readonly Dictionary<Guid, TaskCompletionSource> _making = [];

    // What the server has said last.
    private IReadOnlyList<TaskSummary> _rows = [];
    private IReadOnlyList<TaskSummary> _candidates = [];
    private TaskListResponse _lists = new([], new Dictionary<string, int>());
    private IReadOnlyList<CalendarAccountStatus> _accounts = [];
    private TaskDetail? _detail;
    private int _total, _completedTotal;

    // The same with the changes on their way.
    private IReadOnlyList<TaskListSummary> _shownLists = [];
    private IReadOnlyDictionary<string, int> _views = new Dictionary<string, int>();

    private int _wanted = FirstRows;
    private int _generation;
    private (Guid Id, string? DoneKey)? _selection;
    private Task _refreshing = Task.CompletedTask;
    private bool _isOpen, _isReading, _again;
    private ITimer? _midnight;
    private (string? Code, bool IsOpening) _problem;

    public TaskService(ITaskRepository repository, ILiveService live, ClientSession session, TimeProvider clock)
    {
        (_repository, _session, _clock) = (repository, session, clock);
        live.ChangeReceived += Follow;
        session.Ended += Clear;
    }

    public event Action? Changed;

    public DateOnly Today => DateOnly.FromDateTime(_clock.GetLocalNow().DateTime);
    public TimeZoneInfo Zone => _clock.LocalTimeZone;
    public TaskPlace Place { get; private set; } = TaskPlace.MyDay;
    public string Search { get; private set; } = "";
    public TaskSort Sort => _sorts.GetValueOrDefault(Place) ?? new(Place == TaskPlace.Planned ? "due" : "order");
    public bool CanArrange => Search.Length == 0 && Sort is { By: "order", IsDescending: false } && !HasMoreOpen && Open.Count <= TaskArrangeRequest.Most;
    public IReadOnlyList<TaskListSummary> Lists => _shownLists;
    public TaskListSummary? List => _shownLists.FirstOrDefault(list => list.CalendarId == Place.ListId);
    public TaskListSummary? TargetList => Place.ListId is null ? DefaultList : List is { CanWrite: true } open ? open : null;
    public Guid? SharingAccount => _accounts.FirstOrDefault(account => account.CanOpenShared)?.AccountId;
    public bool CanCreateLists => _accounts.Any(account => account.CanCreateCalendars);
    public IReadOnlyList<TaskSummary> Open { get; private set; } = [];
    public IReadOnlyList<TaskSummary> Completed { get; private set; } = [];
    public int CompletedTotal { get; private set; }
    public bool HasMore => _rows.Count < _total;
    public bool HasMoreOpen => _rows.Count < _total - _completedTotal;
    public IReadOnlyList<TaskSuggestion> Suggestions { get; private set; } = [];
    public bool IsLoaded { get; private set; }
    public bool IsComplete { get; private set; } = true;
    public bool HasReadError { get; private set; }
    public string? Problem
    {
        get => _problem.Code;
        private set => _problem = (value, false);
    }

    public bool IsOpenProblem => _problem.IsOpening;
    public TaskDetail? Selected { get; private set; }
    public bool IsSelectedLoaded { get; private set; }
    public TaskConflict? Conflict { get; private set; }

    private TaskListSummary? DefaultList =>
        _shownLists.FirstOrDefault(list => list is { IsDefault: true, CanWrite: true }) ?? _shownLists.FirstOrDefault(list => list.CanWrite);

    public int CountOf(TaskPlace place) => place.ListId is { } id
        ? _shownLists.FirstOrDefault(list => list.CalendarId == id)?.OpenCount ?? 0 : _views.GetValueOrDefault(place.View);

    public async Task OpenAsync()
    {
        _isOpen = true;
        await RefreshAsync();
        try
        {
            _accounts = await _repository.ListAccountsAsync(_session.Lifetime);
            Changed?.Invoke();
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            // Without it only the command for a new list is missing.
            _session.EndIfRefused(exception);
        }
    }

    public void Leave() => _isOpen = false;

    public Task ShowAsync(TaskPlace place)
    {
        if (place != Place)
        {
            (_selection, _detail, IsSelectedLoaded, Conflict) = (null, null, false, null);
        }

        return StartAsync(place, "");
    }

    public Task SearchAsync(string text) => StartAsync(Place, text.Trim());

    public Task SortAsync(TaskSort sort)
    {
        _sorts[Place] = sort;
        return StartAsync(Place, Search);
    }

    public Task ReadMoreAsync()
    {
        _wanted += LongestPage;
        return RefreshAsync();
    }

    public Task RefreshAsync()
    {
        if (!_isOpen)
        {
            // Another part of the application has made a task. The page reads everything when it opens.
            return Task.CompletedTask;
        }

        // Whoever asks while an answer is on its way wants a newer one.
        _again = true;
        return _isReading ? _refreshing : _refreshing = ReadAsync();

        async Task ReadAsync()
        {
            _isReading = true;
            while (_again)
            {
                _again = false;
                await LoadAsync();
            }

            _isReading = false;
        }
    }

    public void ForgetProblem()
    {
        Problem = null;
        Changed?.Invoke();
    }

    public async Task SelectAsync(TaskSummary task)
    {
        _selection = (task.TaskId, TaskEdit.IsDone(task) ? task.OccurrenceKey : null);
        (_detail, IsSelectedLoaded, Conflict) = (new(task, null, [], [], null, null), false, null);
        Publish();
        await LoadSelectedAsync();
        Publish();
    }

    public async Task<bool> ShowTaskAsync(Guid taskId)
    {
        TaskDetail detail;
        try
        {
            detail = await _repository.GetAsync(taskId, _session.Lifetime);
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            _session.EndIfRefused(exception);
            _problem = _session.Lifetime.IsCancellationRequested ? default : (CodeOf(exception), true);
            Changed?.Invoke();
            return false;
        }

        // Another place closes what is open, so the task is chosen after that and not after the rows are there.
        Problem = null;
        var showing = ShowAsync(TaskPlace.List(detail.Summary.CalendarId));
        _selection = (taskId, TaskEdit.IsDone(detail.Summary) ? detail.Summary.OccurrenceKey : null);
        (_detail, IsSelectedLoaded, Conflict) = (detail, true, null);
        Publish();
        await showing;
        return true;
    }

    public void CloseSelected()
    {
        (_selection, _detail, IsSelectedLoaded, Conflict) = (null, null, false, null);
        Publish();
    }

    public async Task<bool> AddAsync(NewTask task)
    {
        if ((!_isOpen || _lists.Items.Count == 0) && !await ReadListsAsync())
        {
            return false;
        }

        if ((task.ListId is { } wanted ? _shownLists.FirstOrDefault(list => list.CalendarId == wanted) : task.IsForPlace ? TargetList : DefaultList) is not { } target)
        {
            Fail(ProblemCodes.PermissionDenied);
            return false;
        }

        // Somebody who adds a task in a view expects it to appear there.
        var place = task.IsForPlace ? Place : TaskPlace.All;
        var day = task.Due ?? (place == TaskPlace.Planned || task.Recurrence is not null ? Today : null);
        if (task.Recurrence?.Pattern is { } pattern && day is { } from)
        {
            day = TaskRepetition.FirstDay(pattern, from);
        }

        var due = day is { } known ? new EventTime("date", Date: known) : null;
        var reminder = task.RemindAt is { } time ? TaskReminders.ToDraft(time, task.Recurrence is null || target.IsRolling ? null : due, Zone) : null;
        var draft = new TaskDraft(task.Title, task.Notes, Due: due, Importance: place == TaskPlace.Important ? "high" : "normal",
            Reminders: reminder is null ? null : [reminder], Recurrence: task.Recurrence, MyDay: place == TaskPlace.MyDay ? Today : null);
        var id = Guid.CreateVersion7();
        var row = new TaskSummary(id, null, target.CalendarId, target.AccountId, task.Title, "notStarted", false, null, draft.Importance, null, due, task.Recurrence is not null,
            reminder is not null, task.Notes is { Length: > 0 }, 0, 0, draft.MyDay, null, [], null, _clock.GetUtcNow(), target.CanWrite, "");
        return await WriteAsync([new(row, known => known) { IsNew = true }], async token =>
        {
            await WaitForListAsync(target.CalendarId);
            await _repository.CreateAsync(new(id, target.CalendarId, draft), token);
        });
    }

    public Task<bool> ChangeAsync(TaskSummary task, TaskChangeRequest change) =>
        WriteAsync([ToPending(task, change)], async token => Accept(await _repository.ChangeAsync(task.TaskId, change, null, token)));

    public async Task<bool> EditAsync(TaskChangeRequest change, TaskDetail? seen = null)
    {
        if (Selected is not { } selected || _selection is not { } selection)
        {
            return false;
        }

        var shown = _detail;
        Conflict = null;
        return await WriteAsync([ToPending(selected.Summary, change)], async token =>
        {
            // The changes before this one have been answered by now, so this is the version they left.
            for (var version = seen ?? (_selection == selection ? _detail : shown); ;)
            {
                try
                {
                    Accept(await _repository.ChangeAsync(selection.Id, change, version?.Summary.Etag is { Length: > 0 } etag ? etag : null, token));
                    return;
                }
                catch (ApiException exception) when (version is not null && exception.Problem is { Code: ProblemCodes.StateMismatch, Current.Task: { } now })
                {
                    var fits = TaskEdit.FitsOn(change, version, now);
                    Accept(now);
                    if (!fits)
                    {
                        Conflict = _selection == selection ? new(selection.Id, change) : null;
                        throw;
                    }

                    version = now;
                }
            }
        });
    }

    public Task ResolveConflictAsync(bool keepsMine)
    {
        var conflict = Conflict;
        (Conflict, Problem) = (null, null);
        if (keepsMine && conflict is not null)
        {
            // It was refused with the version that is on the screen now, so this time it fits.
            return EditAsync(conflict.Change);
        }

        Changed?.Invoke();
        return Task.CompletedTask;
    }

    public Task SetCompletedAsync(TaskSummary task, bool isCompleted)
    {
        var now = _clock.GetUtcNow();
        return WriteAsync([new(task, row => TaskEdit.Complete(row, isCompleted, now))], async token => Accept(isCompleted
            ? await _repository.CompleteAsync(task.TaskId, task.OccurrenceKey, token) : await _repository.ReopenAsync(task.TaskId, task.OccurrenceKey, token)));
    }

    public Task ArrangeAsync(TaskSummary task, int index)
    {
        var places = TaskOrder.Place(Open, task, index);
        return places.Count == 0 ? Task.CompletedTask : WriteAsync([.. places.Select(place => ToPending(place.Task, new(SortOrder: place.SortOrder)))],
            token => PatientlyAsync(() => _repository.ArrangeAsync(new([.. places.Select(place => new TaskPlacement(place.Task.TaskId, place.SortOrder))]), token), token));
    }

    public Task MoveAsync(TaskSummary task, Guid listId) => listId == task.CalendarId ? Task.CompletedTask
        : WriteAsync([new(task, row => row with { CalendarId = listId, SortOrder = null })], async token =>
        {
            await WaitForListAsync(listId);
            if (Lists.FirstOrDefault(list => list.CalendarId == listId)?.AccountId is not { } account || account == task.AccountId)
            {
                await _repository.MoveAsync(task.TaskId, new(listId), token);
                return;
            }

            // At another server it is made anew, so it gets another id there. The pane goes on showing it.
            var id = Guid.CreateVersion7();
            await _repository.MoveAsync(task.TaskId, new(listId, id, Zone.Id), token);
            if (_selection?.Id == task.TaskId && _detail is { } detail)
            {
                (_selection, _detail, IsSelectedLoaded) = ((id, _selection.Value.DoneKey), detail with { Summary = detail.Summary with { TaskId = id, CalendarId = listId, AccountId = account } }, false);
            }
        });

    public Task DeleteAsync(TaskSummary task)
    {
        if (_selection?.Id == task.TaskId)
        {
            CloseSelected();
        }

        return WriteAsync([new(task, _ => null)], async token =>
        {
            try
            {
                await _repository.DeleteAsync(task.TaskId, token);
            }
            catch (ApiException exception) when (exception.StatusCode == HttpStatusCode.NotFound)
            {
                // Somebody was faster. It is gone, as it should be.
            }
        });
    }

    public async Task CreateListAsync(string name, string? color, Guid? accountId = null)
    {
        if (_accounts.FirstOrDefault(account => account.CanCreateCalendars && (accountId is null || account.AccountId == accountId)) is not { } account)
        {
            return;
        }

        var id = Guid.CreateVersion7();
        var made = new TaskCompletionSource();
        _made.Add(id);
        _making[id] = made;
        if (await WriteListAsync(id, list => list ?? new(id, account.AccountId, name, color ?? "#69797e", null, IsDefault: false, CanWrite: true, CanManage: true, 0),
            async token =>
            {
                try
                {
                    await _repository.CreateListAsync(new(id, account.AccountId, name, color, HoldsEvents: false), token);
                }
                finally
                {
                    _making.Remove(id);
                    made.SetResult();
                }
            }))
        {
            await ShowAsync(TaskPlace.List(id));
        }
    }

    private Task WaitForListAsync(Guid? listId) => listId is { } id && _making.TryGetValue(id, out var made) ? made.Task : Task.CompletedTask;

    public Task ChangeListAsync(Guid listId, CalendarChangeRequest change) => WriteListAsync(listId,
        list => list is null ? null : list with { Name = change.Name ?? list.Name, Color = change.Color ?? list.Color, IsDefault = change.IsDefaultTaskList ?? list.IsDefault },
        token => _repository.ChangeListAsync(listId, change, token));

    public async Task DeleteListAsync(Guid listId)
    {
        var isOpen = Place.ListId == listId;
        var deleting = WriteListAsync(listId, _ => null, token => _repository.DeleteListAsync(listId, token));
        if (isOpen)
        {
            _ = ShowAsync(TaskPlace.All);
        }

        await deleting;
    }

    /// <summary>Waits and tries again when the server says that it was too much at once.</summary>
    private async Task PatientlyAsync(Func<Task> send, CancellationToken cancellationToken)
    {
        for (var pauses = 0; ; pauses++)
        {
            try
            {
                await send();
                return;
            }
            catch (ApiException exception) when (exception.Problem?.Code == ProblemCodes.RateLimited && pauses < MostPauses)
            {
                await Task.Delay(Pause, _clock, cancellationToken);
            }
        }
    }

    private static PendingChange ToPending(TaskSummary task, TaskChangeRequest change) =>
        new(task, row => TaskEdit.Apply(row, change)) { Detail = detail => TaskEdit.Apply(detail, change) };

    private void Follow(ChangeEvent change)
    {
        if (_isOpen && change.Type is StateTypes.Task or StateTypes.Calendar)
        {
            _ = RefreshAsync();
        }
    }

    private Task StartAsync(TaskPlace place, string search)
    {
        if (place != Place || search != Search)
        {
            // The rows of the old place would be nonsense under the new title.
            (_rows, _candidates, _total, _completedTotal, _wanted, IsLoaded, IsComplete) = ([], [], 0, 0, FirstRows, false, true);
        }

        _generation++;
        (Place, Search, HasReadError) = (place, search, false);
        Publish();
        return RefreshAsync();
    }

    private async Task LoadAsync()
    {
        var (generation, place, today) = (_generation, Place, Today);
        if (place.ListId is { } making && _making.ContainsKey(making))
        {
            // It is empty, and somebody can begin to write in it.
            (IsLoaded, HasReadError) = (true, false);
            Publish();
            await WaitForListAsync(making);
            if (generation != _generation)
            {
                return;
            }
        }

        var answered = _pending.Where(change => change.IsAnswered).ToHashSet();
        try
        {
            var lists = _repository.ListListsAsync(today, _session.Lifetime);
            var rows = ReadRowsAsync(new(today, place.View, place.ListId is { } id && Search.Length == 0 ? [id] : null, "any", Search.Length == 0 ? null : Search, Sort.By, Sort.IsDescending));
            var candidates = place == TaskPlace.MyDay && Search.Length == 0 ? ReadCandidatesAsync(today) : Task.FromResult<IReadOnlyList<TaskSummary>>([]);
            await Task.WhenAll(lists, rows, candidates);
            if (generation != _generation)
            {
                return;
            }

            _lists = await lists;
            (_rows, _total, _completedTotal, IsComplete) = await rows;
            _candidates = await candidates;
            (IsLoaded, HasReadError) = (true, false);

            // These are part of the answer now.
            _pending.RemoveAll(answered.Contains);
            await RefreshSelectedAsync();
            StartDay(today);
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            _session.EndIfRefused(exception);
            if (generation == _generation && exception is ApiException { StatusCode: HttpStatusCode.NotFound } && place.ListId is not null)
            {
                // The list was deleted elsewhere.
                _ = StartAsync(TaskPlace.All, "");
            }
            else if (generation == _generation)
            {
                HasReadError = !_session.Lifetime.IsCancellationRequested;
            }
        }

        Publish();
    }

    private async Task<bool> ReadListsAsync()
    {
        try
        {
            _lists = await _repository.ListListsAsync(Today, _session.Lifetime);
            Publish();
            return true;
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            _session.EndIfRefused(exception);
            Fail(CodeOf(exception));
            return false;
        }
    }

    /// <summary>Reads as many rows as somebody has asked for, open ones first.</summary>
    private async Task<(IReadOnlyList<TaskSummary> Rows, int Total, int CompletedTotal, bool IsComplete)> ReadRowsAsync(TaskQuery query)
    {
        if (Search.Length > 0)
        {
            query = query with { View = TaskPlace.All.View };
        }

        var rows = new List<TaskSummary>();
        while (true)
        {
            var window = await _repository.QueryAsync(query with { Position = rows.Count, Limit = Math.Min(LongestPage, _wanted - rows.Count) }, _session.Lifetime);
            rows.AddRange(window.Items);
            if (rows.Count >= _wanted || rows.Count >= window.Total || window.Items.Count == 0)
            {
                // Two pages of a list that changes in between can overlap.
                return ([.. rows.DistinctBy(row => (row.TaskId, row.OccurrenceKey))], window.Total, window.CompletedTotal, window.LoadingCalendarIds.All(_made.Contains));
            }
        }
    }

    private async Task<IReadOnlyList<TaskSummary>> ReadCandidatesAsync(DateOnly today)
    {
        var due = _repository.QueryAsync(new(today, "planned", SortBy: "due", Limit: LongestPage), _session.Lifetime);
        var recent = _repository.QueryAsync(new(today, SortBy: "created", Descending: true, Limit: 3 * TaskSuggestions.MostOfAKind), _session.Lifetime);
        await Task.WhenAll(due, recent);
        return [.. (await due).Items, .. (await recent).Items];
    }

    /// <summary>Follows the row of the open task, and reads the rest again if it has another version.</summary>
    private async Task RefreshSelectedAsync()
    {
        if (_selection is not { DoneKey: null } selection || _detail is not { } detail)
        {
            return;
        }

        if (IsSelectedLoaded && _rows.FirstOrDefault(row => row.TaskId == selection.Id && !(row.IsRecurring && row.IsCompleted)) is { } row && row.Etag == detail.Summary.Etag)
        {
            _detail = detail with { Summary = row };
            return;
        }

        if (!_pending.Any(change => change.Seed.TaskId == selection.Id && change.IsNew))
        {
            await LoadSelectedAsync();
        }
    }

    private async Task LoadSelectedAsync()
    {
        if (_selection is not { } selection)
        {
            return;
        }

        try
        {
            if (_queues.TryGetValue(selection.Id, out var writing))
            {
                // Perhaps it is just being created.
                await writing;
            }

            var detail = await _repository.GetAsync(selection.Id, _session.Lifetime);
            if (_selection == selection)
            {
                // A finished occurrence keeps the line it was opened from. The rest is that of the series.
                (_detail, IsSelectedLoaded) = (selection.DoneKey is null ? detail : detail with { Summary = _detail!.Summary }, true);
            }
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            _session.EndIfRefused(exception);
            if (_selection == selection)
            {
                _problem = (CodeOf(exception), true);
                if (exception is ApiException { StatusCode: HttpStatusCode.NotFound })
                {
                    (_selection, _detail, Conflict) = (null, null, null);
                }
            }
        }
    }

    /// <summary>Shows changes, sends them after all that came before for the same task, and takes them back if that fails.</summary>
    private async Task<bool> WriteAsync(IReadOnlyList<PendingChange> changes, Func<CancellationToken, Task> send)
    {
        if (changes.Count == 0)
        {
            return true;
        }

        var id = changes[0].Seed.TaskId;
        var before = _queues.GetValueOrDefault(id, Task.CompletedTask);

        // The next change goes on inside of SetResult, on the one thread that everything here relies on.
        var done = new TaskCompletionSource();
        _queues[id] = done.Task;
        _pending.AddRange(changes);
        Problem = null;
        Publish();
        try
        {
            await before;
            await send(_session.Lifetime);
            foreach (var change in changes)
            {
                change.IsAnswered = true;
            }

            Release();
            await RefreshAsync();
            return true;
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            _session.EndIfRefused(exception);
            Problem = _session.Lifetime.IsCancellationRequested ? null : CodeOf(exception);
            Release();
            _ = RefreshAsync();
            return false;
        }
        finally
        {
            // One that is stored stays until the rows have been read again, so that nothing jumps back in between.
            _pending.RemoveAll(change => changes.Contains(change) && !(change.IsAnswered && _isOpen));
            Publish();
        }

        void Release()
        {
            done.TrySetResult();
            if (_queues.GetValueOrDefault(id) == done.Task)
            {
                _queues.Remove(id);
            }
        }
    }

    /// <param name="change">What becomes of the list. It gets null if there is none yet and gives null if there is none any more.</param>
    private async Task<bool> WriteListAsync(Guid id, Func<TaskListSummary?, TaskListSummary?> change, Func<CancellationToken, Task> send)
    {
        _listChanges[id] = change;
        Problem = null;
        Publish();
        try
        {
            await send(_session.Lifetime);
            await RefreshAsync();
            return true;
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            _session.EndIfRefused(exception);
            Problem = _session.Lifetime.IsCancellationRequested ? null : CodeOf(exception);
            _ = RefreshAsync();
            return false;
        }
        finally
        {
            if (_listChanges.GetValueOrDefault(id) == change)
            {
                _listChanges.Remove(id);
            }

            Publish();
        }
    }

    private static string CodeOf(Exception exception) => exception is ApiException { Problem.Code: { } code } ? code : "offline";

    private void Fail(string code)
    {
        Problem = code;
        Changed?.Invoke();
    }

    /// <summary>Takes over what the server has made of the open task. The rows follow when they are read again.</summary>
    private void Accept(TaskDetail answer)
    {
        if (_selection is { DoneKey: null } selection && selection.Id == answer.Summary.TaskId)
        {
            (_detail, IsSelectedLoaded) = (answer, true);
        }
    }

    /// <summary>Lays the changes on their way over what the server has said.</summary>
    private void Publish()
    {
        var today = Today;
        var rows = _rows.ToList();
        var touched = new Dictionary<(Guid, string?), TaskSummary?>();
        foreach (var change in _pending)
        {
            var index = rows.FindIndex(row => (row.TaskId, row.OccurrenceKey) == change.Key);
            if (change.IsNew && rows.Exists(row => row.TaskId == change.Seed.TaskId))
            {
                // The answer to it is still on its way, but the rows already have it.
                continue;
            }

            var row = index < 0 ? change.Seed : rows[index];
            touched.TryAdd(change.Key, index < 0 && change.IsNew ? null : row);
            if (index >= 0)
            {
                rows.RemoveAt(index);
            }

            if (change.Row(row) is { } changed)
            {
                rows.Insert(index < 0 ? rows.Count : index, changed);
            }
        }

        var lists = ApplyListChanges();
        rows.RemoveAll(row => _listChanges.ContainsKey(row.CalendarId) && lists.All(list => list.CalendarId != row.CalendarId));
        var here = rows.Where(row => Search.Length > 0 || Place.Contains(row, today)).ToList();
        Open = [.. TaskOrder.Sort(here.Where(row => !TaskEdit.IsDone(row)), Sort, Zone)];
        Completed = [.. here.Where(TaskEdit.IsDone).OrderByDescending(row => row.CompletedAt ?? DateTimeOffset.MinValue)];
        CompletedTotal = _completedTotal + Completed.Count - _rows.Count(TaskEdit.IsDone);
        Suggestions = Place != TaskPlace.MyDay || Search.Length > 0 ? []
            : TaskSuggestions.Choose(_candidates.Select(row => _pending.Where(change => change.Key == (row.TaskId, row.OccurrenceKey)).Aggregate((TaskSummary?)row, (task, change) => task is null ? null : change.Row(task)))
                .OfType<TaskSummary>().Concat(rows), today, Zone);
        Selected = _detail is not { } detail ? null : _pending.Where(change => change.Seed.TaskId == detail.Summary.TaskId)
            .Aggregate(detail, (shown, change) => change.Detail?.Invoke(shown) ?? shown with { Summary = change.Row(shown.Summary) ?? shown.Summary });

        // The numbers beside views and lists follow as well.
        int Difference(TaskPlace place) => touched.Sum(entry =>
            IsOpenIn(rows.FirstOrDefault(row => (row.TaskId, row.OccurrenceKey) == entry.Key), place, today) - IsOpenIn(entry.Value, place, today));
        _shownLists = [.. lists.Select(list => list with { OpenCount = Math.Max(0, list.OpenCount + Difference(TaskPlace.List(list.CalendarId))) })];
        _views = _lists.Views.ToDictionary(entry => entry.Key, entry => Math.Max(0, entry.Value + Difference(new(entry.Key))));
        Changed?.Invoke();
    }

    private List<TaskListSummary> ApplyListChanges()
    {
        var lists = _lists.Items.ToList();
        foreach (var (id, change) in _listChanges)
        {
            var index = lists.FindIndex(list => list.CalendarId == id);
            var changed = change(index < 0 ? null : lists[index]);
            if (index >= 0)
            {
                lists.RemoveAt(index);
            }

            if (changed is null)
            {
                continue;
            }

            if (changed.IsDefault)
            {
                // Only one list can be the one for new tasks.
                lists = [.. lists.Select(list => list with { IsDefault = false })];
            }

            lists.Insert(index < 0 ? lists.Count : index, changed);
        }

        return lists;
    }

    /// <summary>One or none. A task that repeats stays open when an occurrence is done, because the next one takes its place.</summary>
    private static int IsOpenIn(TaskSummary? task, TaskPlace place, DateOnly today) =>
        task is not null && (!TaskEdit.IsDone(task) || task.IsRecurring) && place.Contains(task, today) ? 1 : 0;

    /// <summary>My Day empties itself at midnight, also in a tab that stays open.</summary>
    private void StartDay(DateOnly today)
    {
        _midnight?.Dispose();
        var tomorrow = today.AddDays(1).ToDateTime(default);
        var wait = new DateTimeOffset(tomorrow, Zone.GetUtcOffset(tomorrow)) - _clock.GetUtcNow() + TimeSpan.FromSeconds(1);
        _midnight = _clock.CreateTimer(_ => _ = _isOpen ? RefreshAsync() : Task.CompletedTask, null, wait > TimeSpan.Zero ? wait : TimeSpan.FromMinutes(1), Timeout.InfiniteTimeSpan);
    }

    private void Clear()
    {
        _midnight?.Dispose();
        (_isOpen, _rows, _candidates, _lists, _accounts) = (false, [], [], new([], new Dictionary<string, int>()), []);
        (_selection, _detail, IsLoaded, Problem, Conflict) = (null, null, false, null, null);
        _pending.Clear();
        _listChanges.Clear();
        Publish();
    }

    /// <summary>A change that is on the screen but not known to be stored.</summary>
    /// <param name="seed">The task as it was on the screen, for a view that does not have it yet.</param>
    /// <param name="row">Null if it goes away.</param>
    private sealed class PendingChange(TaskSummary seed, Func<TaskSummary, TaskSummary?> row)
    {
        public TaskSummary Seed => seed;
        public (Guid, string?) Key => (seed.TaskId, seed.OccurrenceKey);
        public Func<TaskSummary, TaskSummary?> Row => row;
        public bool IsNew { get; init; }
        public Func<TaskDetail, TaskDetail>? Detail { get; init; }

        /// <summary>The server has it. It stays visible until the rows have been read again.</summary>
        public bool IsAnswered { get; set; }
    }
}
