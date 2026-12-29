using System.Net;
using Cowlook.Client.Core.Repositories;
using Cowlook.Client.Core.Services;
using Cowlook.Contracts;
using Xunit;

namespace Cowlook.Tests;

/// <summary>What the screen shows while the server has not answered, and after it has refused.</summary>
public sealed class TaskServiceTests : IDisposable
{
    private readonly FakeTab _tab = new();
    private readonly Store _store = new();
    private readonly ClientSession _session;
    private readonly HurriedClock _clock = new();
    private readonly TaskService _tasks;

    public TaskServiceTests()
    {
        _session = new(_tab);
        _tasks = new(_store, _tab, _session, _clock);
    }

    public void Dispose() => _session.Dispose();

    [Fact]
    public async Task A_new_task_is_there_at_once_and_has_what_its_view_stands_for()
    {
        await _tasks.OpenAsync();
        var gate = _store.Hold();
        var adding = _tasks.AddAsync(new("Water the plants"));
        var row = Assert.Single(_tasks.Open);
        Assert.Equal(("Water the plants", _tasks.Today, 1), (row.Title, row.MyDay, _tasks.CountOf(TaskPlace.MyDay)));
        gate.SetResult();
        Assert.True(await adding);
        Assert.Equal(row.TaskId, Assert.Single(_tasks.Open).TaskId);
        Assert.Equal((1, 1), (_tasks.CountOf(TaskPlace.MyDay), _tasks.List?.OpenCount ?? _tasks.Lists[0].OpenCount));

        await _tasks.ShowAsync(TaskPlace.Important);
        await _tasks.AddAsync(new("Call the bank"));
        Assert.Equal("high", Assert.Single(_tasks.Open).Importance);
        await _tasks.ShowAsync(TaskPlace.Planned);
        await _tasks.AddAsync(new("Pack"));
        Assert.Equal(_tasks.Today, Assert.Single(_tasks.Open).Due?.Date);
    }

    [Fact]
    public async Task The_pane_follows_a_task_into_another_mailbox_where_it_has_another_id()
    {
        var other = _store.AddOther("Partner");
        var task = _store.Put(TaskRulesTests.Task("Paint", order: 1));
        await _tasks.OpenAsync();
        await _tasks.ShowAsync(TaskPlace.All);
        await _tasks.SelectAsync(task);
        await _tasks.MoveAsync(task, other);
        var moved = Assert.Single(_tasks.Open);
        Assert.NotEqual(task.TaskId, moved.TaskId);
        Assert.Equal((other, moved.TaskId, true, null), (moved.CalendarId, _tasks.Selected?.Summary.TaskId, _tasks.IsSelectedLoaded, _tasks.Problem));
    }

    [Fact]
    public async Task What_the_server_refuses_disappears_again()
    {
        var task = _store.Put(TaskRulesTests.Task("Paint", order: 1));
        await _tasks.OpenAsync();
        await _tasks.ShowAsync(TaskPlace.All);
        _store.Refusal = new(HttpStatusCode.ServiceUnavailable, new("", "", 503, "provider-unreachable", "trace"));

        await _tasks.SetCompletedAsync(task, true);
        Assert.Equal("provider-unreachable", _tasks.Problem);
        Assert.Equal((1, 0, 1), (_tasks.Open.Count, _tasks.CompletedTotal, _tasks.CountOf(TaskPlace.All)));
        Assert.False(await _tasks.AddAsync(new("Another")));
        Assert.Single(_tasks.Open);
        await _tasks.DeleteAsync(task);
        Assert.Single(_tasks.Open);
        Assert.False(await _tasks.ChangeAsync(task, new(Title: "Paint the door")));
        Assert.Equal("Paint", _tasks.Open[0].Title);

        _store.Refusal = null;
        await _tasks.SetCompletedAsync(task, true);
        Assert.Null(_tasks.Problem);
        Assert.Equal((0, 1, 0), (_tasks.Open.Count, _tasks.CompletedTotal, _tasks.CountOf(TaskPlace.All)));
        Assert.Equal("Paint", Assert.Single(_tasks.Completed).Title);
    }

    [Fact]
    public async Task An_answer_from_before_a_change_does_not_hide_it()
    {
        var task = _store.Put(TaskRulesTests.Task("Paint"));
        await _tasks.OpenAsync();
        await _tasks.ShowAsync(TaskPlace.All);
        var gate = _store.Hold();
        var completing = _tasks.SetCompletedAsync(task, true);

        // Something else has changed, and the rows are read while the change is still on its way.
        _store.Put(TaskRulesTests.Task("New from the phone"));
        _tab.Raise(StateTypes.Task);
        await _tasks.RefreshAsync();
        Assert.Equal("New from the phone", Assert.Single(_tasks.Open).Title);
        Assert.Equal("Paint", Assert.Single(_tasks.Completed).Title);
        gate.SetResult();
        await completing;
        Assert.Single(_tasks.Open);
        Assert.Single(_tasks.Completed);
    }

    [Fact]
    public async Task Changes_of_one_task_arrive_in_the_order_they_were_made()
    {
        var task = _store.Put(TaskRulesTests.Task("a"));
        await _tasks.OpenAsync();
        await _tasks.ShowAsync(TaskPlace.All);
        await _tasks.SelectAsync(task);
        var gate = _store.Hold();
        var first = _tasks.EditAsync(new(Title: "ab"));
        var second = _tasks.EditAsync(new(Title: "abc"));
        Assert.Equal(("abc", "abc"), (_tasks.Selected!.Summary.Title, _tasks.Open[0].Title));
        gate.SetResult();
        Assert.True(await first);
        Assert.True(await second);
        Assert.Equal(["ab", "abc"], _store.Titles);
        Assert.Null(_tasks.Conflict);
    }

    [Fact]
    public async Task The_same_field_changed_elsewhere_asks_and_another_one_does_not()
    {
        var task = _store.Put(TaskRulesTests.Task("a"));
        await _tasks.OpenAsync();
        await _tasks.ShowAsync(TaskPlace.All);
        await _tasks.SelectAsync(task);

        _store.Change(task.TaskId, detail => detail with { Notes = "from the phone" });
        Assert.True(await _tasks.EditAsync(new(Title: "b")));
        Assert.Equal(("b", "from the phone"), (_tasks.Selected!.Summary.Title, _tasks.Selected.Notes));

        _store.Change(task.TaskId, detail => detail with { Notes = "once more" });
        Assert.False(await _tasks.EditAsync(new(Notes: "mine")));
        Assert.NotNull(_tasks.Conflict);
        Assert.Equal("once more", _tasks.Selected!.Notes);
        await _tasks.ResolveConflictAsync(keepsMine: true);
        Assert.Equal(("mine", (TaskConflict?)null), (_tasks.Selected!.Notes, _tasks.Conflict));

        _store.Change(task.TaskId, detail => detail with { Notes = "again" });
        Assert.False(await _tasks.EditAsync(new(Notes: "mine as well")));
        await _tasks.ResolveConflictAsync(keepsMine: false);
        Assert.Equal(("again", (string?)null), (_tasks.Selected!.Notes, _tasks.Problem));
    }

    [Fact]
    public async Task What_arrives_while_somebody_types_is_not_overwritten()
    {
        var task = _store.Put(TaskRulesTests.Task("a"));
        await _tasks.OpenAsync();
        await _tasks.ShowAsync(TaskPlace.All);
        await _tasks.SelectAsync(task);
        var seen = _tasks.Selected!;

        // The stream brings the new version to the screen, but the field still holds what was typed on the old one.
        _store.Change(task.TaskId, detail => detail with { Notes = "from the phone" });
        _tab.Raise(StateTypes.Task);
        Assert.Equal("from the phone", _tasks.Selected!.Notes);
        Assert.False(await _tasks.EditAsync(new(Notes: "mine"), seen));
        Assert.Equal(("from the phone", true), (_tasks.Selected!.Notes, _tasks.Conflict is not null));
        await _tasks.ResolveConflictAsync(keepsMine: false);

        // Another field has nothing to do with it.
        Assert.True(await _tasks.EditAsync(new(Title: "b"), seen));
        Assert.Equal(("b", "from the phone"), (_tasks.Selected!.Summary.Title, _tasks.Selected.Notes));
    }

    [Fact]
    public async Task A_link_opens_the_list_of_a_task_and_its_details()
    {
        await _tasks.OpenAsync();
        await _tasks.CreateListAsync("Garden", "#107c10");
        await _tasks.AddAsync(new("Dig"));
        var (id, garden) = (_tasks.Open[0].TaskId, _tasks.Place);
        await _tasks.ShowAsync(TaskPlace.MyDay);
        Assert.True(await _tasks.ShowTaskAsync(id));
        Assert.Equal((garden, "Dig", true, null), (_tasks.Place, _tasks.Selected?.Summary.Title, _tasks.IsSelectedLoaded, _tasks.Problem));

        // One that is gone changes nothing on the screen, and is named as what it is.
        await _tasks.ShowAsync(TaskPlace.MyDay);
        Assert.False(await _tasks.ShowTaskAsync(Guid.NewGuid()));
        Assert.Equal((TaskPlace.MyDay, null, ProblemCodes.NotFound, true), (_tasks.Place, _tasks.Selected, _tasks.Problem, _tasks.IsOpenProblem));
        Assert.True(await _tasks.ShowTaskAsync(id));
        Assert.Equal((null, false), (_tasks.Problem, _tasks.IsOpenProblem));
    }

    [Fact]
    public async Task A_slow_view_does_not_replace_the_one_that_was_opened_after_it()
    {
        _store.Put(TaskRulesTests.Task("plain"));
        _store.Put(TaskRulesTests.Task("star") with { Importance = "high" });
        await _tasks.OpenAsync();
        var gate = _store.HoldReads();
        var slow = _tasks.ShowAsync(TaskPlace.All);
        var next = _tasks.ShowAsync(TaskPlace.Important);
        Assert.False(_tasks.IsLoaded);
        gate.SetResult();
        await Task.WhenAll(slow, next);
        Assert.Equal("star", Assert.Single(_tasks.Open).Title);
        Assert.True(_tasks.IsLoaded);
    }

    [Fact]
    public async Task The_day_changes_in_an_open_tab()
    {
        _store.Put(TaskRulesTests.Task("for today") with { MyDay = DateOnly.FromDateTime(_clock.GetLocalNow().DateTime) });
        await _tasks.OpenAsync();
        Assert.Single(_tasks.Open);
        _clock.Advance(TimeSpan.FromDays(1));
        await _tasks.RefreshAsync();
        Assert.Empty(_tasks.Open);
        Assert.Equal(0, _tasks.CountOf(TaskPlace.MyDay));
    }

    [Fact]
    public async Task A_list_is_renamed_at_once_and_a_deleted_one_leaves_its_page()
    {
        await _tasks.OpenAsync();
        await _tasks.CreateListAsync("Garden", "#107c10");
        Assert.Equal("Garden", _tasks.List?.Name);
        var id = _tasks.List!.CalendarId;
        var gate = _store.Hold();
        var renaming = _tasks.ChangeListAsync(id, new(Name: "Balcony"));
        Assert.Equal("Balcony", _tasks.List?.Name);
        gate.SetResult();
        await renaming;
        _store.Refusal = new(HttpStatusCode.Forbidden, new("", "", 403, "permission-denied", "trace"));
        await _tasks.DeleteListAsync(id);
        Assert.Contains(_tasks.Lists, list => list.CalendarId == id);
        Assert.Equal("permission-denied", _tasks.Problem);
        _store.Refusal = null;
        await _tasks.DeleteListAsync(id);
        Assert.DoesNotContain(_tasks.Lists, list => list.CalendarId == id);
        Assert.Equal(TaskPlace.All, _tasks.Place);
    }

    [Fact]
    public async Task A_task_that_is_typed_while_its_list_is_being_made_goes_into_that_list()
    {
        await _tasks.OpenAsync();
        var gate = _store.Hold();
        var making = _tasks.CreateListAsync("Garden", "#107c10");
        var id = _tasks.Lists.Single(list => list.Name == "Garden").CalendarId;
        var showing = _tasks.ShowAsync(TaskPlace.List(id));
        Assert.Equal((id, true), (_tasks.TargetList!.CalendarId, _tasks.IsLoaded));
        var adding = _tasks.AddAsync(new("Dig"));
        Assert.Equal((id, "Dig"), (Assert.Single(_tasks.Open).CalendarId, _tasks.Open[0].Title));
        gate.SetResult();
        await Task.WhenAll(making, showing);
        Assert.True(await adding);
        Assert.Equal((id, id, "Dig"), (_tasks.Place.ListId, Assert.Single(_tasks.Open).CalendarId, _tasks.Open[0].Title));
    }

    [Fact]
    public async Task Without_its_list_a_task_is_not_put_anywhere_else()
    {
        await _tasks.OpenAsync();
        var gate = _store.Hold();
        var making = _tasks.CreateListAsync("Garden", "#107c10");
        var id = _tasks.Lists.Single(list => list.Name == "Garden").CalendarId;
        var showing = _tasks.ShowAsync(TaskPlace.List(id));
        var adding = _tasks.AddAsync(new("Dig"));
        _store.Refusal = new(HttpStatusCode.ServiceUnavailable, new("", "", 503, "provider-unreachable", "trace"));
        gate.SetResult();
        await Task.WhenAll(making, showing);
        Assert.False(await adding);
        await _tasks.ShowAsync(TaskPlace.All);
        Assert.Empty(_tasks.Open);
        Assert.DoesNotContain(_tasks.Lists, list => list.CalendarId == id);
    }

    [Fact]
    public async Task A_list_that_is_being_deleted_does_not_come_back_with_an_answer_from_before()
    {
        await _tasks.OpenAsync();
        await _tasks.CreateListAsync("Garden", "#107c10");
        var id = _tasks.List!.CalendarId;
        await _tasks.AddAsync(new("Dig"));
        var gate = _store.Hold();
        var deleting = _tasks.DeleteListAsync(id);
        await _tasks.RefreshAsync();
        Assert.DoesNotContain(_tasks.Lists, list => list.CalendarId == id);
        Assert.Empty(_tasks.Open);
        _store.Refusal = new(HttpStatusCode.ServiceUnavailable, new("", "", 503, "provider-unreachable", "trace"));
        gate.SetResult();
        await deleting;
        Assert.Contains(_tasks.Lists, list => list.CalendarId == id);
        Assert.Equal("Dig", Assert.Single(_tasks.Open).Title);
    }

    [Fact]
    public async Task An_arrangement_is_one_step_that_succeeds_or_leaves_everything_as_it_was()
    {
        for (var number = 0; number < 40; number++)
        {
            _store.Put(TaskRulesTests.Task($"{number:00}"));
        }

        await _tasks.OpenAsync();
        await _tasks.ShowAsync(TaskPlace.All);
        var before = _tasks.Open.Select(task => task.Title).ToArray();
        _store.WritesLeft = 0;
        await _tasks.ArrangeAsync(_tasks.Open[0], 5);
        await _tasks.RefreshAsync();
        Assert.Equal("provider-unreachable", _tasks.Problem);
        Assert.All(_tasks.Open, task => Assert.Null(task.SortOrder));
        Assert.Equal(before, _tasks.Open.Select(task => task.Title));

        _store.WritesLeft = 1;
        await _tasks.ArrangeAsync(_tasks.Open[0], 5);
        await _tasks.RefreshAsync();
        Assert.Null(_tasks.Problem);
        Assert.Equal([.. before[1..6], before[0], .. before[6..]], _tasks.Open.Select(task => task.Title));
    }

    [Fact]
    public async Task A_server_that_asks_for_patience_gets_it()
    {
        for (var number = 0; number < 20; number++)
        {
            _store.Put(TaskRulesTests.Task($"{number:00}"));
        }

        await _tasks.OpenAsync();
        await _tasks.ShowAsync(TaskPlace.All);
        var last = _tasks.Open[^1].Title;
        _store.TooFast = 9;
        await _tasks.ArrangeAsync(_tasks.Open[^1], 0);
        Assert.Equal((null, 0, last), (_tasks.Problem, _store.TooFast, _tasks.Open[0].Title));
    }

    [Fact]
    public async Task Only_a_list_of_a_sensible_length_is_arranged_by_hand()
    {
        for (var number = 0; number < 501; number++)
        {
            _store.Put(TaskRulesTests.Task($"{number}"));
        }

        await _tasks.OpenAsync();
        await _tasks.ShowAsync(TaskPlace.All);
        Assert.Equal((200, true, false), (_tasks.Open.Count, _tasks.HasMoreOpen, _tasks.CanArrange));
        await _tasks.ReadMoreAsync();
        Assert.Equal((501, false, false), (_tasks.Open.Count, _tasks.HasMoreOpen, _tasks.CanArrange));
        await _tasks.DeleteAsync(_tasks.Open[0]);
        Assert.True(_tasks.CanArrange);
    }

    /// <summary>Nobody waits for a short pause in a test. The timer for midnight stays as it is.</summary>
    private sealed class HurriedClock : TimeProvider
    {
        private TimeSpan _ahead;

        public override DateTimeOffset GetUtcNow() => new DateTimeOffset(2026, 12, 27, 12, 0, 0, TimeSpan.Zero) + _ahead;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
            base.CreateTimer(callback, state, dueTime < TimeSpan.FromMinutes(5) ? TimeSpan.Zero : dueTime, period);

        public void Advance(TimeSpan elapsed) => _ahead += elapsed;
    }

    /// <summary>A server that remembers, can be slow and can refuse. It has the same rules as the real one, as far as they matter here.</summary>
    private sealed class Store : ITaskRepository
    {
        private static readonly string[] Views = ["myDay", "important", "planned", "assigned", "all"];

        private readonly Guid _account = Guid.NewGuid();
        private readonly List<CalendarSummary> _lists = [];
        private readonly Dictionary<Guid, Guid> _others = [];
        private readonly List<TaskDetail> _tasks = [];
        private TaskCompletionSource? _gate, _readGate;
        private int _version = 1;

        public Store() => _lists.Add(List(Guid.Empty, "Tasks"));

        public ApiException? Refusal { get; set; }
        public List<string> Titles { get; } = [];

        /// <summary>After so many changes the server is gone. Null for never.</summary>
        public int? WritesLeft { get; set; }

        /// <summary>So many changes are refused because they come too fast.</summary>
        public int TooFast { get; set; }

        // What waits goes on inside of SetResult and not on another thread. A browser has only one, and the services rely on it.
        public TaskCompletionSource Hold() => _gate = new();

        public TaskCompletionSource HoldReads() => _readGate = new();

        public TaskSummary Put(TaskSummary task)
        {
            _tasks.Add(TaskRulesTests.Detail(task with { AccountId = _account }));
            return _tasks[^1].Summary;
        }

        public TaskDetail Change(Guid id, Func<TaskDetail, TaskDetail> change)
        {
            var index = _tasks.FindIndex(task => task.Summary.TaskId == id);
            var changed = change(_tasks[index]);
            return _tasks[index] = changed with { Summary = changed.Summary with { Etag = $"{++_version}" } };
        }

        public async Task<TaskListResponse> ListListsAsync(DateOnly today, CancellationToken cancellationToken)
        {
            await (_readGate?.Task ?? Task.CompletedTask);
            var open = _tasks.Where(task => !task.Summary.IsCompleted).Select(task => task.Summary).ToList();
            return new([.. _lists.Select(list => new TaskListSummary(list.Id, AccountOf(list.Id), list.Name, list.Color, null, list.Id == Guid.Empty, true, true, open.Count(task => task.CalendarId == list.Id)))],
                Views.ToDictionary(view => view, view => open.Count(task => new TaskPlace(view).Contains(task, today))));
        }

        public Task<IReadOnlyList<CalendarAccountStatus>> ListAccountsAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<CalendarAccountStatus>>([new(_account, "current", CanCreateCalendars: true)]);

        public async Task<TaskWindow> QueryAsync(TaskQuery query, CancellationToken cancellationToken)
        {
            await (_readGate?.Task ?? Task.CompletedTask);
            Require(query.CalendarIds ?? []);
            var found = _tasks.Select(task => task.Summary).Where(task => (query.Status == "any" || !task.IsCompleted) && (query.CalendarIds?.Contains(task.CalendarId) ?? true)
                && new TaskPlace(query.View).Contains(task, query.Today)).OrderBy(task => task.IsCompleted).ToList();
            return new([.. found.Skip(query.Position).Take(query.Limit)], found.Count, found.Count(task => task.IsCompleted), query.Position, []);
        }

        /// <summary>The server refuses a list it does not have.</summary>
        private void Require(IEnumerable<Guid> lists)
        {
            if (lists.Any(id => _lists.All(list => list.Id != id)))
            {
                throw new ApiException(HttpStatusCode.NotFound, new("", "", 404, ProblemCodes.NotFound, "trace"));
            }
        }

        public Task<TaskDetail> GetAsync(Guid id, CancellationToken cancellationToken) => _tasks.Find(task => task.Summary.TaskId == id) is { } found
            ? Task.FromResult(found) : Task.FromException<TaskDetail>(new ApiException(HttpStatusCode.NotFound, new("", "", 404, ProblemCodes.NotFound, "trace")));

        public async Task<TaskDetail> CreateAsync(TaskCreateRequest request, CancellationToken cancellationToken)
        {
            await WriteAsync();
            Require([request.CalendarId]);
            var draft = request.Task;
            Put(TaskRulesTests.Task(draft.Title) with { TaskId = request.Id, CalendarId = request.CalendarId, Due = draft.Due, Importance = draft.Importance, MyDay = draft.MyDay });
            return _tasks[^1];
        }

        public async Task<TaskDetail> ChangeAsync(Guid id, TaskChangeRequest change, string? etag, CancellationToken cancellationToken)
        {
            await WriteAsync();
            var now = _tasks.Single(task => task.Summary.TaskId == id);
            if (etag is not null && etag != now.Summary.Etag)
            {
                throw new ApiException(HttpStatusCode.PreconditionFailed, new("", "", 412, ProblemCodes.StateMismatch, "trace", CurrentEtag: now.Summary.Etag, Current: new(Task: now)));
            }

            Titles.AddRange(change.Title is { } title ? [title] : []);
            return Change(id, task => TaskEdit.Apply(task, change));
        }

        public Task<TaskDetail> CompleteAsync(Guid id, string? occurrenceKey, CancellationToken cancellationToken) => SetCompletedAsync(id, true);

        public Task<TaskDetail> ReopenAsync(Guid id, string? occurrenceKey, CancellationToken cancellationToken) => SetCompletedAsync(id, false);

        public async Task MoveAsync(Guid id, ItemMoveRequest request, CancellationToken cancellationToken)
        {
            await WriteAsync();
            Require([request.CalendarId]);
            Assert.Equal(_others.ContainsKey(request.CalendarId), request.NewId is not null);
            Change(id, task => task with { Summary = task.Summary with { TaskId = request.NewId ?? id, CalendarId = request.CalendarId, AccountId = AccountOf(request.CalendarId) } });
        }

        /// <summary>A list of an added mailbox.</summary>
        public Guid AddOther(string name)
        {
            var id = Guid.NewGuid();
            _lists.Add(List(id, name));
            _others[id] = Guid.NewGuid();
            return id;
        }

        private Guid AccountOf(Guid listId) => _others.GetValueOrDefault(listId, _account);

        public async Task ArrangeAsync(TaskArrangeRequest request, CancellationToken cancellationToken)
        {
            await WriteAsync();
            foreach (var place in request.Tasks)
            {
                Change(place.TaskId, task => TaskEdit.Apply(task, new TaskChangeRequest(SortOrder: place.SortOrder)));
            }
        }

        public async Task DeleteAsync(Guid id, CancellationToken cancellationToken)
        {
            await WriteAsync();
            _tasks.RemoveAll(task => task.Summary.TaskId == id);
        }

        public async Task<CalendarSummary> CreateListAsync(CalendarCreateRequest request, CancellationToken cancellationToken)
        {
            await WriteAsync();
            _lists.Add(List(request.Id, request.Name));
            return _lists[^1];
        }

        public async Task<CalendarSummary> ChangeListAsync(Guid id, CalendarChangeRequest change, CancellationToken cancellationToken)
        {
            await WriteAsync();
            var index = _lists.FindIndex(list => list.Id == id);
            return _lists[index] = _lists[index] with { Name = change.Name ?? _lists[index].Name };
        }

        public async Task DeleteListAsync(Guid id, CancellationToken cancellationToken)
        {
            await WriteAsync();
            _lists.RemoveAll(list => list.Id == id);
        }

        private async Task<TaskDetail> SetCompletedAsync(Guid id, bool isCompleted)
        {
            await WriteAsync();
            return Change(id, task => task with { Summary = TaskEdit.Complete(task.Summary, isCompleted, DateTimeOffset.UnixEpoch) });
        }

        private async Task WriteAsync()
        {
            await (_gate?.Task ?? Task.CompletedTask);
            if (TooFast > 0)
            {
                TooFast--;
                throw new ApiException(HttpStatusCode.TooManyRequests, new("", "", 429, ProblemCodes.RateLimited, "trace"));
            }

            if (WritesLeft is { } left)
            {
                WritesLeft = left > 0 ? left - 1 : throw new ApiException(HttpStatusCode.ServiceUnavailable, new("", "", 503, "provider-unreachable", "trace"));
            }

            if (Refusal is not null)
            {
                throw Refusal;
            }
        }

        private CalendarSummary List(Guid id, string name) => new(id, _account, name, null, "#0078d4", "own", "owner", null, false, true, true, 1, true, false, id == Guid.Empty, true, true, false, default!, true);
    }
}
