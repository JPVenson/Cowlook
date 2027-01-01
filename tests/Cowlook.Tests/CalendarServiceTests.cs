using System.Net;
using Cowlook.Client.Core.Repositories;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Core.Services.Calendars;
using Cowlook.Contracts;
using Xunit;
using static Cowlook.Tests.CalendarSample;

namespace Cowlook.Tests;

/// <summary>Calendars, their events and reminders in the browser, without HTTP and with a clock that is turned by hand.</summary>
public sealed class CalendarServiceTests : IDisposable
{
    private static readonly DateOnly Monday = new(2026, 12, 14);

    private readonly ManualClock _clock = new(new(2026, 12, 14, 8, 0, 0, TimeSpan.Zero), TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin"));
    private readonly FakeRepository _repository = new();
    private readonly FakeLive _live = new();
    private readonly ClientSession _session = new(new FakeNavigator());
    private readonly CalendarService _service;

    public CalendarServiceTests() => _service = new(_repository, new SettingsService(new NoSettings(), _session), _live, _session, _clock);

    public void Dispose() => _session.Dispose();

    [Fact]
    public async Task A_window_is_asked_by_the_month_and_only_once()
    {
        _repository.Stored = [Event("2026-12-15T09:00", "2026-12-15T10:00", "in"), Event("2026-12-22T09:00", "2026-12-22T10:00", "out")];
        await OpenAsync();
        Assert.Equal(["in"], _service.Items.Select(item => item.Event.Title));
        Assert.Single(_repository.Queries);
        Assert.Equal((new DateTimeOffset(2026, 11, 30, 0, 0, 0, TimeSpan.Zero), "Europe/Berlin"), (_repository.Queries[0].Start, _repository.Queries[0].Zone));
        await _service.ShowAsync(Monday.AddDays(7), Monday.AddDays(14));
        Assert.Equal(["out"], _service.Items.Select(item => item.Event.Title));
        Assert.Single(_repository.Queries);
        await _service.ShowAsync(new(2026, 12, 28), new(2027, 1, 4));
        Assert.Equal(2, _repository.Queries.Count);
    }

    [Fact]
    public async Task Other_days_are_read_for_the_paper_and_the_screen_stays_as_it_is()
    {
        _repository.Stored = [Event("2026-12-15T09:00", "2026-12-15T10:00", "in"), Event("2027-01-12T09:00", "2027-01-12T10:00", "later")];
        await OpenAsync();
        var range = await _service.ReadRangeAsync(Monday.AddDays(7), new(2027, 2, 1));
        Assert.Equal(["later"], range.Items.Select(item => item.Event.Title));
        Assert.Equal((false, false), (range.HasFailed, range.IsTruncated));
        Assert.Equal(["in"], _service.Items.Select(item => item.Event.Title));

        _repository.Failures.Enqueue(new HttpRequestException("offline"));
        Assert.True((await _service.ReadRangeAsync(new(2027, 3, 1), new(2027, 3, 2))).HasFailed);
        Assert.False(_service.HasReadError);
    }

    [Fact]
    public async Task A_search_waits_for_the_last_letter_and_follows_what_changes()
    {
        var search = new EventSearchService(_repository, _live, _session, _clock);
        _repository.Stored = [Event("2026-12-15T09:00", "2026-12-15T10:00", "next"), Event("2026-12-01T09:00", "2026-12-01T10:00", "last")];
        var typed = Enumerable.Range(1, 3).Select(length => search.SearchAsync("harbour"[..length])).ToArray();
        Assert.True(search.IsSearching);
        _clock.Advance(TimeSpan.FromSeconds(1));
        await Task.WhenAll(typed);
        Assert.Equal(["har"], _repository.Searches);
        Assert.Equal(("next", "last", false), (Assert.Single(search.Upcoming).Event.Title, Assert.Single(search.Past).Event.Title, search.IsSearching));

        // Without an answer the hits stay, and somebody can try again.
        _repository.Failures.Enqueue(new HttpRequestException("offline"));
        _live.Tell(new(AccountId, StateTypes.Event, "2"));
        _clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal((2, true, 1), (_repository.Searches.Count, search.HasError, search.Upcoming.Count));

        await search.SearchAsync("");
        _live.Tell(new(AccountId, StateTypes.Event, "3"));
        _clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal((2, false, 0), (_repository.Searches.Count, search.HasError, search.Upcoming.Count + search.Past.Count));
    }

    [Fact]
    public async Task A_long_file_is_sent_until_everything_is_done()
    {
        var steps = new List<int?>();
        var outcome = await _service.ImportAsync(CalendarId, [File("long", 5)], now => steps.Add(now.Part?.Next));
        Assert.Equal((new ImportResponse(5, 5, 0, 0, null), null, 0), (outcome.Result, outcome.Problem, outcome.Refused.Count));
        Assert.Equal([null, 2, 4, null], steps);
    }

    [Fact]
    public async Task Of_several_files_the_good_ones_are_taken_and_the_others_named()
    {
        _repository.Failures.Enqueue(Refusal(422, ProblemCodes.NoCalendar));
        var steps = new List<int>();
        var outcome = await _service.ImportAsync(CalendarId, [File("letter", 5), File("one", 1), new("folder", 0, _ => Task.FromResult<byte[]?>(null)), new("huge", 11 << 20, _ => throw new InvalidOperationException()), File("three", 3)],
            now => steps.Add(now.File));
        Assert.Equal((new ImportResponse(4, 4, 0, 0, null), null), (outcome.Result, outcome.Problem));
        Assert.Equal([new("letter", ProblemCodes.NoCalendar), new("folder", ProblemCodes.NoCalendar), new("huge", ProblemCodes.LimitExceeded)], outcome.Refused);
        Assert.Equal([0, 1, 1, 2, 3, 4, 4, 4], steps);

        // Without an answer it makes no sense to go on.
        _repository.Failures.Enqueue(new HttpRequestException("offline"));
        outcome = await _service.ImportAsync(CalendarId, [File("one", 1), File("two", 2)], _ => { });
        Assert.Equal((null, EventResult.NoAnswer, 0), (outcome.Result, outcome.Problem, outcome.Refused.Count));
    }

    private static LocalFile File(string name, int length) => new(name, length, _ => Task.FromResult<byte[]?>(new byte[length]));

    [Fact]
    public async Task Hiding_a_calendar_needs_no_events_and_an_error_shows_it_again()
    {
        _repository.Stored = [Event("2026-12-15T09:00", "2026-12-15T10:00")];
        await OpenAsync();
        _repository.Gate = new();
        var hiding = _service.SetVisibleAsync(CalendarId, false);
        Assert.Empty(_service.Items);
        _repository.Gate.SetException(Refusal(503, ProblemCodes.ProviderUnreachable));
        await hiding;
        Assert.Single(_service.Items);
        Assert.True(_service.HasListError);
        Assert.Single(_repository.Queries);
    }

    [Fact]
    public async Task A_new_event_is_there_at_once_and_replaced_by_what_the_server_stored()
    {
        await OpenAsync();
        _repository.Gate = new();
        var edit = EventEdit.Create(CalendarId, new(2026, 12, 15, 9, 0, 0), new(2026, 12, 15, 10, 0, 0), false, _service.Zone, 15);
        edit.Title = "Dentist";
        var saving = _service.CreateAsync(edit.EventId, CalendarId, edit.ToDraft());
        var guess = Assert.Single(_service.Items);
        Assert.Equal(("Dentist", true, false), (guess.Event.Title, guess.IsPending, guess.Event.CanEdit));
        _repository.Stored = [Event("2026-12-15T09:00", "2026-12-15T10:00", "Dentist!", id: edit.EventId)];
        _repository.Gate.SetResult();
        Assert.True((await saving).IsDone);
        var stored = Assert.Single(_service.Items);
        Assert.Equal(("Dentist!", false), (stored.Event.Title, stored.IsPending));
    }

    [Fact]
    public async Task A_moved_event_goes_back_when_the_server_refuses()
    {
        _repository.Stored = [Event("2026-12-15T09:00", "2026-12-15T10:00")];
        await OpenAsync();
        var item = _service.Items[0];
        _repository.Gate = new();
        var moving = _service.MoveAsync(new(item, item.Start.AddHours(2), item.End.AddHours(3)), "all");
        Assert.Equal((11, 13, true), (_service.Items[0].Start.Hour, _service.Items[0].End.Hour, _service.Items[0].IsPending));
        _repository.Gate.SetException(Refusal(412, ProblemCodes.StateMismatch, new(Event: Detail(item.Event with { Title = "Other" }))));
        var result = await moving;
        Assert.Equal((ProblemCodes.StateMismatch, "Other"), (result.Code, result.Current!.Summary.Title));
        Assert.Equal((9, 10, false), (_service.Items[0].Start.Hour, _service.Items[0].End.Hour, _service.Items[0].IsPending));
        Assert.Equal(("2026-12-15T11:00:00", "\"1\""), (_repository.LastChange!.Set.Start!.Local, _repository.LastEtag));
    }

    [Fact]
    public async Task One_thing_changes_at_once_and_only_that_is_sent()
    {
        _repository.Stored = [Event("2026-12-15T09:00", "2026-12-15T10:00")];
        await OpenAsync();
        var item = _service.Items[0];
        _repository.Gate = new();
        var changing = _service.ChangeAsync(item.Event, new(Title: "Harbour", ShowAs: "free", Classification: "private"), "all");
        Assert.Equal(("Harbour", "free", "private", item.Start, true), (_service.Items[0].Event.Title, _service.Items[0].Event.ShowAs, _service.Items[0].Event.Classification, _service.Items[0].Start, _service.Items[0].IsPending));
        _repository.Gate.SetException(Refusal(403, ProblemCodes.PermissionDenied));
        Assert.Equal(ProblemCodes.PermissionDenied, (await changing).Code);
        Assert.Equal((item.Event.Title, false), (_service.Items[0].Event.Title, _service.Items[0].IsPending));
        Assert.Equal((new EventPatch(Title: "Harbour", ShowAs: "free", Classification: "private"), "all"), (_repository.LastChange!.Set, _repository.LastChange.Scope));
    }

    [Fact]
    public async Task Scopes_reach_the_occurrences_they_mean()
    {
        var series = Guid.CreateVersion7();
        _repository.Stored = [.. Enumerable.Range(14, 5).Select(day => Event($"2026-12-{day}T09:00", $"2026-12-{day}T10:00", id: series, key: $"202612{day}T080000Z"))];
        await OpenAsync();
        Assert.Equal(5, _service.Items.Count);
        var middle = _service.Items[2];
        foreach (var (scope, hours) in new[] { ("this", new[] { 9, 9, 10, 9, 9 }), ("following", [9, 9, 10, 10, 10]), ("all", [10, 10, 10, 10, 10]) })
        {
            _repository.Gate = new();
            var moving = _service.MoveAsync(new(middle, middle.Start.AddHours(1), middle.End.AddHours(1)), scope);
            Assert.Equal(hours, _service.Items.Select(item => item.Start.Hour));
            _repository.Gate.SetException(Refusal(409, ProblemCodes.ExceptionsAffected));
            Assert.Equal(ProblemCodes.ExceptionsAffected, (await moving).Code);
            Assert.Equal((scope, scope == "all" ? null : middle.Event.OccurrenceKey, scope == "following"),
                (_repository.LastChange!.Scope, _repository.LastChange.OccurrenceKey, _repository.LastChange.NewEventId is not null));
        }

        // The whole series is changed from its first occurrence, not from the one on the screen.
        Assert.Equal("2026-12-14T10:00:00", _repository.LastChange!.Set.Start!.Local);

        _repository.Gate = new();
        var deleting = _service.DeleteAsync(middle.Event, "following");
        Assert.Equal([14, 15], _service.Items.Select(item => item.Start.Day));
        _repository.Gate.SetResult();
        Assert.True((await deleting).IsDone);
    }

    [Fact]
    public async Task A_lost_answer_is_asked_for_again_without_a_second_effect()
    {
        _repository.Stored = [Event("2026-12-15T09:00", "2026-12-15T10:00")];
        await OpenAsync();
        var item = _service.Items[0];
        var moved = Event("2026-12-15T11:00", "2026-12-15T12:00", id: item.Event.EventId, etag: "\"2\"");
        _repository.Failures.Enqueue(new HttpRequestException("lost"));
        _repository.Failures.Enqueue(Refusal(412, ProblemCodes.StateMismatch, new(Event: Detail(moved))));
        var moving = _service.MoveAsync(new(item, item.Start.AddHours(2), item.End.AddHours(2)), "all");
        _repository.Stored = [moved];
        _clock.Advance(TimeSpan.FromSeconds(3));
        Assert.True((await moving).IsDone);
        Assert.Equal(11, _service.Items[0].Start.Hour);

        // Nobody answers at all: after three attempts the event is back where it was.
        for (var attempt = 0; attempt < 3; attempt++)
        {
            _repository.Failures.Enqueue(new HttpRequestException("lost"));
        }

        moving = _service.MoveAsync(new(_service.Items[0], item.Start, item.End), "all");
        for (var second = 0; second < 10 && !moving.IsCompleted; second++)
        {
            _clock.Advance(TimeSpan.FromSeconds(1));
            await Task.Yield();
        }

        Assert.Equal(EventResult.NoAnswer, (await moving).Code);
        Assert.Equal(11, _service.Items[0].Start.Hour);
    }

    [Fact]
    public async Task A_new_version_that_looks_the_same_is_no_reason_to_ask()
    {
        var series = Event("2026-12-15T09:00", "2026-12-15T10:00");
        _repository.Stored = [series];
        await OpenAsync();
        var item = _service.Items[0];

        // An attendee has answered: another version, and nothing anybody could see.
        _repository.Stored = [series with { Etag = "\"2\"" }];
        _repository.Failures.Enqueue(Refusal(412, ProblemCodes.StateMismatch));
        Assert.True((await _service.MoveAsync(new(item, item.Start.AddHours(1), item.End.AddHours(1)), "all")).IsDone);
        Assert.Equal("\"2\"", _repository.LastEtag);

        // Somebody has moved it: that is one.
        _repository.Stored = [Event("2026-12-15T14:00", "2026-12-15T15:00", id: series.EventId, etag: "\"3\"")];
        _repository.Failures.Enqueue(Refusal(412, ProblemCodes.StateMismatch));
        Assert.Equal(ProblemCodes.StateMismatch, (await _service.MoveAsync(new(item, item.Start.AddHours(1), item.End.AddHours(1)), "all")).Code);

        // In the form only the fields that are changed there count.
        var form = EventEdit.Open(Detail(series), "all", _service.Zone, null);
        form.Title = "Mine";
        Assert.False(form.CollidesWith(Detail(series with { Location = "Room 2", Etag = "\"2\"" })));
        Assert.True(form.CollidesWith(Detail(series with { Title = "Theirs" })));
        form.MoveStart(form.StartDate, new(11, 0), DayOfWeek.Monday);
        Assert.True(form.CollidesWith(Detail(_repository.Stored[0])));
    }

    [Fact]
    public async Task Two_quick_changes_of_one_event_follow_each_other_and_do_not_collide()
    {
        _repository.Stored = [Event("2026-12-15T09:00", "2026-12-15T10:00")];
        await OpenAsync();
        var item = _service.Items[0];
        _repository.Gate = new();
        var first = _service.MoveAsync(new(item, item.Start.AddHours(1), item.End.AddHours(1)), "all");
        var second = _service.DeleteAsync(item.Event, "all");
        Assert.Empty(_service.Items);
        Assert.Null(_repository.LastDeletedEtag);

        // The deletion was asked for while the event still had its old version.
        _repository.Stored = [Event("2026-12-15T10:00", "2026-12-15T11:00", id: item.Event.EventId, etag: "\"2\"")];
        _repository.Gate.SetResult();
        Assert.True((await first).IsDone);
        Assert.True((await second).IsDone);
        Assert.Equal(("\"1\"", "\"2\""), (_repository.LastEtag, _repository.LastDeletedEtag));
    }

    [Fact]
    public async Task Changes_elsewhere_are_read_once_and_a_failure_keeps_what_is_known()
    {
        _repository.Stored = [Event("2026-12-15T09:00", "2026-12-15T10:00")];
        await OpenAsync();
        _repository.Stored = [];
        _live.Tell(new(AccountId, StateTypes.Event, "2", [CalendarId]));
        _live.Tell(new(AccountId, StateTypes.Event, "3", [CalendarId]));
        Assert.Single(_repository.Queries);
        _clock.Advance(TimeSpan.FromMilliseconds(200));
        Assert.Empty(_service.Items);
        Assert.Equal(2, _repository.Queries.Count);

        _repository.Stored = [Event("2026-12-16T09:00", "2026-12-16T10:00")];
        await _service.ReloadAsync();
        _repository.Failures.Enqueue(new HttpRequestException("offline"));
        await _service.ReloadAsync();
        Assert.True(_service.HasReadError);
        Assert.Single(_service.Items);
        await _service.ReloadAsync();
        Assert.False(_service.HasReadError);
    }

    [Fact]
    public async Task A_reminder_appears_on_time_and_returns_after_a_snooze()
    {
        var now = _clock.GetUtcNow();
        var repository = new FakeReminders { Items = [Reminder("a", now.AddMinutes(5)), Reminder("b", now.AddMinutes(-1))], Until = now.AddHours(24) };
        using var service = new ReminderService(repository, _live, _session, _clock);
        var arrivals = 0;
        service.Arrived += () => arrivals++;
        await service.LoadAsync();
        Assert.Equal(("b", 1), (Assert.Single(service.Due).Id, arrivals));
        _clock.Advance(TimeSpan.FromMinutes(4));
        Assert.Single(service.Due);
        _clock.Advance(TimeSpan.FromMinutes(2));
        Assert.Equal(("b a", 2), (string.Join(' ', service.Due.Select(item => item.Id)), arrivals));

        await service.SnoozeAsync(["a"], 10);
        Assert.Equal(["b"], service.Due.Select(item => item.Id));
        _clock.Advance(TimeSpan.FromMinutes(11));
        Assert.Equal((2, 3), (service.Due.Count, arrivals));

        repository.Refuses = true;
        await service.DismissAsync(["a", "b"]);
        Assert.Equal((2, true), (service.Due.Count, service.HasError));
        repository.Refuses = false;
        await service.DismissAsync(["a", "b"]);
        Assert.Empty(service.Due);

        // The list is asked again before it ends.
        var asked = repository.Asked;
        _clock.Advance(TimeSpan.FromHours(24));
        Assert.True(repository.Asked > asked);
    }

    private static DueReminder Reminder(string id, DateTimeOffset due) =>
        new(id, "event", Guid.CreateVersion7(), null, CalendarId, AccountId, id, null, null, null, false, null, due, "pending");

    private static ApiException Refusal(int status, string code, CurrentState? current = null) => new((HttpStatusCode)status, new("", "", status, code, "trace", Current: current, Count: 2));

    private async Task OpenAsync()
    {
        await _service.OpenAsync();
        await _service.ShowAsync(Monday, Monday.AddDays(7));
    }

    private sealed class FakeNavigator : INavigator
    {
        public void OpenLogin()
        {
        }

        public void Visit(string address)
        {
        }

        public void Reload()
        {
        }

        public void Leave(string address)
        {
        }
    }

    private sealed class NoSettings : ISettingsRepository
    {
        public Task<SettingsDocument> GetAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<SettingsDocument> SaveAsync(ViewSettingsPatch patch, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class FakeLive : ILiveService
    {
        public event Action<IReadOnlyList<Guid>>? NewMail { add { } remove { } }
        public event Action? ConnectionChanged { add { } remove { } }
        public event Action<ChangeEvent>? ChangeReceived;

        public bool IsConnected => true;

        public Task RunAsync() => Task.CompletedTask;

        public void Tell(ChangeEvent change) => ChangeReceived?.Invoke(change);
    }

    private sealed class FakeReminders : IReminderRepository
    {
        public IReadOnlyList<DueReminder> Items { get; init; } = [];
        public DateTimeOffset Until { get; init; }
        public bool Refuses { get; set; }
        public int Asked { get; private set; }

        public Task<ReminderListResponse> ListAsync(string zone, CancellationToken cancellationToken)
        {
            Asked++;
            return Task.FromResult(new ReminderListResponse(Items, Until));
        }

        public Task SnoozeAsync(ReminderSnoozeRequest request, CancellationToken cancellationToken) => AnswerAsync();

        public Task DismissAsync(ReminderDismissRequest request, CancellationToken cancellationToken) => AnswerAsync();

        private Task AnswerAsync() => Refuses ? Task.FromException(new HttpRequestException("offline")) : Task.CompletedTask;
    }

    private sealed class FakeRepository : ICalendarRepository
    {
        public IReadOnlyList<EventSummary> Stored { get; set; } = [];
        public List<EventQuery> Queries { get; } = [];

        /// <summary>Holds the next change until the test decides how it ends.</summary>
        public TaskCompletionSource? Gate { get; set; }
        public Queue<Exception> Failures { get; } = new();
        public EventChangeRequest? LastChange { get; private set; }
        public string? LastEtag { get; private set; }

        public Task<CalendarListResponse> ListAsync(CancellationToken cancellationToken) => Task.FromResult(new CalendarListResponse([Calendar()], [new(AccountId, "current", true)], []));

        public Task<EventWindow> QueryEventsAsync(EventQuery query, CancellationToken cancellationToken)
        {
            Queries.Add(query);
            return Failures.TryDequeue(out var failure) ? Task.FromException<EventWindow>(failure) : Task.FromResult(new EventWindow(Stored, false, []));
        }

        public List<string> Searches { get; } = [];

        public Task<EventSearchResult> SearchEventsAsync(EventSearch search, CancellationToken cancellationToken)
        {
            Searches.Add(search.Text);
            return Failures.TryDequeue(out var failure) ? Task.FromException<EventSearchResult>(failure) : Task.FromResult(new EventSearchResult(Stored, 1, false));
        }

        /// <summary>Takes two events with each request.</summary>
        public Task<ImportResponse> ImportAsync(Guid id, byte[] file, string zone, int start, CancellationToken cancellationToken) =>
            Failures.TryDequeue(out var failure) ? Task.FromException<ImportResponse>(failure)
                : Task.FromResult(new ImportResponse(file.Length, Math.Min(2, file.Length - start), 0, 0, start + 2 < file.Length ? start + 2 : null));

        public async Task<CalendarSummary> ChangeAsync(Guid id, CalendarChangeRequest request, CancellationToken cancellationToken)
        {
            await PassAsync();
            return Calendar(isVisible: request.IsVisible ?? true);
        }

        public async Task<EventChangeResponse> CreateEventAsync(EventCreateRequest request, CancellationToken cancellationToken)
        {
            await PassAsync();
            return new(Detail(Stored[0]));
        }

        public async Task<EventChangeResponse> ChangeEventAsync(Guid id, EventChangeRequest request, string? etag, CancellationToken cancellationToken)
        {
            (LastChange, LastEtag) = (request, etag);
            await PassAsync();
            return new(Detail(Stored[0]));
        }

        public string? LastDeletedEtag { get; private set; }

        public Task DeleteEventAsync(Guid id, string scope, string? occurrenceKey, string? etag, CancellationToken cancellationToken)
        {
            LastDeletedEtag = etag;
            return PassAsync();
        }

        public Task<EventDetail> GetEventAsync(Guid id, string? occurrenceKey, string zone, CancellationToken cancellationToken) => Task.FromResult(Detail(Stored[0]));

        public Task<CalendarSummary> CreateAsync(CalendarCreateRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task DeleteAsync(Guid id, CancellationToken cancellationToken) => throw new NotSupportedException();
        public string GetExportAddress(Guid id) => throw new NotSupportedException();

        public Task<CalendarPublication> GetPublicationAsync(Guid calendarId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<CalendarPublication> PublishAsync(Guid calendarId, CalendarPublicationRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task WithdrawAsync(Guid calendarId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public string GetFileAddress(Guid eventId, string fileId) => $"{eventId}/{fileId}";
        public Task<CalendarRefreshResponse> RefreshAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<CalendarSourceSummary> AddSourceAsync(CalendarSourceCreateRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<CalendarSourceSummary> ChangeSourceAsync(Guid id, CalendarSourceChangeRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task DeleteSourceAsync(Guid id, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task MoveEventAsync(Guid id, ItemMoveRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<EventChangeResponse> RespondAsync(Guid id, EventAnswerRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<RoomList> ListRoomsAsync(Guid accountId, CancellationToken cancellationToken) => throw new NotSupportedException();

        private Task PassAsync() => Failures.TryDequeue(out var failure) ? Task.FromException(failure) : Gate?.Task ?? Task.CompletedTask;
    }
}
