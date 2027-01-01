using Cowlook.Client.Core.Repositories;
using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services.Calendars;

/// <remarks>
/// Events are read by the month, so going back and forth in a month asks nothing. A change stands beside what was read until
/// the server has confirmed it and the days were read again; only then the guess is dropped.
/// </remarks>
public sealed class CalendarService : ICalendarService
{
    /// <summary>What was looked at longer ago is read again.</summary>
    private const int MaxMonths = 8;
    private const int Attempts = 3;

    /// <summary>Several changes in a row are read once.</summary>
    private static readonly TimeSpan SettleTime = TimeSpan.FromMilliseconds(150);
    private static readonly TimeSpan PrefetchDelay = TimeSpan.FromMilliseconds(300);

    private readonly ICalendarRepository _repository;
    private readonly ISettingsService _settings;
    private readonly ClientSession _session;
    private readonly TimeProvider _clock;
    private readonly Dictionary<DateOnly, Month> _months = [];
    private readonly List<PendingChange> _pending = [];

    /// <summary>The last change of each event that is on its way. The next one of the same event waits for it.</summary>
    private readonly Dictionary<Guid, Task> _writing = [];

    /// <summary>Which version followed on another through a change made here, so that nobody collides with themselves.</summary>
    private readonly Dictionary<(Guid EventId, string Etag), string> _renewed = [];
    private (DateOnly Start, DateOnly End) _shown;
    private IReadOnlyList<CalendarItem>? _items;
    private bool _showsDeclined;
    private bool _isSettling;
    private bool _isSynchronising;
    private int _visits;

    public CalendarService(ICalendarRepository repository, ISettingsService settings, ILiveService live, ClientSession session, TimeProvider clock)
    {
        (_repository, _settings, _session, _clock) = (repository, settings, session, clock);
        live.ChangeReceived += Follow;
        session.Ended += Clear;
    }

    public event Action? Changed;

    public string Zone => _clock.LocalTimeZone.Id;
    public DateTime Now => _clock.GetLocalNow().DateTime;
    public DateOnly Today => DateOnly.FromDateTime(Now);
    public IReadOnlyList<CalendarSummary> Calendars { get; private set; } = [];
    public IReadOnlyList<CalendarAccountStatus> Accounts { get; private set; } = [];
    public IReadOnlyList<CalendarSourceSummary> Sources { get; private set; } = [];
    public bool HasCalendars { get; private set; }
    public bool HasListError { get; private set; }
    public CalendarSummary? DefaultCalendar => Calendars.FirstOrDefault(calendar => calendar is { IsDefault: true, CanWrite: true }) ?? Calendars.FirstOrDefault(calendar => calendar.CanWrite);
    public IReadOnlyList<CalendarItem> Items => _items ??= Project(_shown.Start, _shown.End);
    public bool IsLoading => _isSynchronising || ShownMonths().Any(month => _months.GetValueOrDefault(month) is { Running: > 0 });
    public bool HasReadError => ShownMonths().Any(month => _months.GetValueOrDefault(month) is { HasFailed: true });
    public bool IsTruncated => ShownMonths().Any(month => _months.GetValueOrDefault(month) is { IsTruncated: true });

    public EventSeed? Seed { get; set; }

    public EventFilter Filter { get; set; } = new();

    public Task OpenAsync() => HasCalendars ? Task.CompletedTask : LoadCalendarsAsync();

    public async Task ShowAsync(DateOnly start, DateOnly before)
    {
        (_shown, _items) = ((start, before), null);
        if (_showsDeclined != _settings.Calendar.ShowDeclined)
        {
            _showsDeclined = _settings.Calendar.ShowDeclined;
            MarkStale(null);
        }

        var visit = ++_visits;
        await ReadAsync(ShownMonths());
        _ = PrefetchAsync(visit);
    }

    public async Task<CalendarRange> ReadRangeAsync(DateOnly start, DateOnly before)
    {
        DateOnly[] wanted = [.. MonthsOf(start, before)];
        await ReadAsync(wanted);

        // What the screen asked for a moment ago is not asked for again, but may still be on its way.
        while (!_session.Lifetime.IsCancellationRequested && wanted.Any(month => _months.GetValueOrDefault(month) is { Running: > 0 }))
        {
            await Task.Delay(SettleTime, _clock, _session.Lifetime).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext);
        }

        Month?[] months = [.. wanted.Select(month => _months.GetValueOrDefault(month))];
        return new(Project(start, before), months.Any(month => month is null or { HasFailed: true }), months.Any(month => month is { IsTruncated: true }));
    }

    public Task ReloadAsync()
    {
        MarkStale(null);
        return ReadAsync(ShownMonths());
    }

    public async Task<bool> SynchroniseAsync()
    {
        _isSynchronising = true;
        Notify();
        try
        {
            var answer = await _repository.RefreshAsync(_session.Lifetime);
            Accounts = answer.Accounts;
            await LoadCalendarsAsync();
            await ReloadAsync();
            return answer.Accounts.All(account => account.State != "failed");
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            _session.EndIfRefused(exception);
            return false;
        }
        finally
        {
            _isSynchronising = false;
            Notify();
        }
    }

    public Task SetVisibleAsync(Guid calendarId, bool isVisible) => ChangeCalendarAsync(calendarId, new(IsVisible: isVisible));

    public async Task ShowOnlyAsync(Guid calendarId)
    {
        foreach (var calendar in Calendars.Where(calendar => calendar.IsVisible != (calendar.Id == calendarId)).ToArray())
        {
            await SetVisibleAsync(calendar.Id, calendar.Id == calendarId);
        }
    }

    public async Task<bool> ChangeCalendarAsync(Guid calendarId, CalendarChangeRequest request)
    {
        if (FindCalendar(calendarId) is not { } before)
        {
            return false;
        }

        HasListError = false;
        Replace(before with
        {
            Name = request.Name ?? before.Name,
            Color = request.Color ?? before.Color,
            IsVisible = request.IsVisible ?? before.IsVisible,
            SortOrder = request.SortOrder ?? before.SortOrder,
            RemindersEnabled = request.RemindersEnabled ?? before.RemindersEnabled,
            MakesBusy = request.MakesBusy ?? before.MakesBusy
        });
        try
        {
            Replace(await _repository.ChangeAsync(calendarId, request, _session.Lifetime));
            if (request.IsVisible == true)
            {
                await ReloadAsync();
            }
            else if (request.IsDefault == true)
            {
                await LoadCalendarsAsync();
            }

            return true;
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            HasListError = true;
            _session.EndIfRefused(exception);
            Replace(before);
            return false;
        }
    }

    public Task MoveCalendarAsync(Guid calendarId, int offset)
    {
        if (FindCalendar(calendarId) is not { } moved)
        {
            return Task.CompletedTask;
        }

        CalendarSummary[] all = [.. Calendars.Where(calendar => calendar.AccountId == moved.AccountId)];
        CalendarSummary[] others = [.. all.Where(calendar => calendar.Id != calendarId)];
        var index = all.Index().First(entry => entry.Item.Id == calendarId).Index + offset;
        if (index < 0 || index > others.Length)
        {
            return Task.CompletedTask;
        }

        var before = index == 0 ? others[0].SortOrder - 2 : others[index - 1].SortOrder;
        var after = index == others.Length ? others[^1].SortOrder + 2 : others[index].SortOrder;
        return ChangeCalendarAsync(calendarId, new(SortOrder: (before + after) / 2));
    }

    public async Task<bool> CreateCalendarAsync(string name, string? color, Guid? accountId = null)
    {
        HasListError = false;
        try
        {
            if (Accounts.FirstOrDefault(account => account.CanCreateCalendars && (accountId is null || account.AccountId == accountId)) is not { } account)
            {
                return false;
            }

            await _repository.CreateAsync(new(Guid.CreateVersion7(), account.AccountId, name, color), _session.Lifetime);
            await LoadCalendarsAsync();
            return true;
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            ReportListError(exception);
            return false;
        }
    }

    public async Task<bool> DeleteCalendarAsync(Guid calendarId)
    {
        HasListError = false;
        try
        {
            await _repository.DeleteAsync(calendarId, _session.Lifetime);
            Calendars = [.. Calendars.Where(calendar => calendar.Id != calendarId)];
            Notify();
            return true;
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            ReportListError(exception);
            return false;
        }
    }

    public Task<ImportOutcome> ImportAsync(Guid calendarId, IReadOnlyList<LocalFile> files, Action<ImportProgress> progressed) =>
        FileImport.RunAsync(_session, files, (file, start) => _repository.ImportAsync(calendarId, file, Zone, start, _session.Lifetime), progressed, ProblemCodes.NoCalendar, EventResult.NoAnswer);

    public Task<CalendarPublication?> GetPublicationAsync(Guid calendarId) => TryPublicationAsync(() => _repository.GetPublicationAsync(calendarId, _session.Lifetime), calendarId);

    public Task<CalendarPublication?> PublishAsync(Guid calendarId, CalendarPublicationRequest request) =>
        TryPublicationAsync(() => _repository.PublishAsync(calendarId, request, _session.Lifetime), calendarId);

    public async Task<bool> WithdrawAsync(Guid calendarId) => await TryPublicationAsync(async () =>
    {
        await _repository.WithdrawAsync(calendarId, _session.Lifetime);
        return new CalendarPublication(null);
    }, calendarId) is not null;

    private async Task<CalendarPublication?> TryPublicationAsync(Func<Task<CalendarPublication>> request, Guid calendarId)
    {
        try
        {
            var publication = await request();
            Calendars = [.. Calendars.Select(calendar => calendar.Id == calendarId ? calendar with { IsPublished = publication.Address is not null } : calendar)];
            Notify();
            return publication;
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            _session.EndIfRefused(exception);
            return null;
        }
    }

    public string GetFileAddress(Guid eventId, string fileId) => _repository.GetFileAddress(eventId, fileId);

    public string GetExportAddress(Guid calendarId) => _repository.GetExportAddress(calendarId);

    public Task<string?> AddOwnSourceAsync(Guid id, string kind, string region, string name, string language) => AddSourceAsync(id, kind, region, name, null, null, language);

    public Task<string?> AddSourceAsync(Guid id, string kind, string address, string? name, string? userName, string? password) =>
        AddSourceAsync(id, kind, address, name, userName, password, "en");

    private Task<string?> AddSourceAsync(Guid id, string kind, string address, string? name, string? userName, string? password, string language) =>
        (Accounts.FirstOrDefault(account => account.CanCreateCalendars) ?? (Accounts.Count == 0 ? null : Accounts[0])) is { } account
            ? TryChangeSourcesAsync(() => _repository.AddSourceAsync(new(id, account.AccountId, kind, address, name, userName, password, language), _session.Lifetime))
            : Task.FromResult<string?>(EventResult.NoAnswer);

    public Task<string?> ChangeSourceAsync(Guid sourceId, CalendarSourceChangeRequest request) =>
        TryChangeSourcesAsync(() => _repository.ChangeSourceAsync(sourceId, request, _session.Lifetime));

    public async Task<bool> RemoveSourceAsync(Guid sourceId)
    {
        HasListError = false;
        try
        {
            await _repository.DeleteSourceAsync(sourceId, _session.Lifetime);
            Sources = [.. Sources.Where(source => source.Id != sourceId)];
            Calendars = [.. Calendars.Where(calendar => calendar.SourceId != sourceId)];
            Notify();
            return true;
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            ReportListError(exception);
            return false;
        }
    }

    public CalendarSummary? FindCalendar(Guid calendarId) => Calendars.FirstOrDefault(calendar => calendar.Id == calendarId);

    public async Task<EventDetail?> GetAsync(Guid eventId, string? occurrenceKey)
    {
        try
        {
            return await _repository.GetEventAsync(eventId, occurrenceKey, Zone, _session.Lifetime);
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            _session.EndIfRefused(exception);
            return null;
        }
    }

    public Task<EventResult> CreateAsync(Guid eventId, Guid calendarId, EventDraft draft)
    {
        // In another zone than the one on the screen only the server knows where the card belongs.
        var guess = Guess(eventId, calendarId, draft);
        return WriteAsync(new(eventId, summary => summary, guess), null, async (_, _) =>
            (await _repository.CreateEventAsync(new(eventId, calendarId, draft, Zone), _session.Lifetime)).Event);
    }

    public Task<EventResult> SaveAsync(EventEdit edit, string exceptions = "fail", bool overwrites = false)
    {
        var original = edit.Original ?? throw new InvalidOperationException("A new event is created, not changed.");
        var patch = edit.ToPatch();
        TimeSpan startBy = default, endBy = default;
        if (patch is { Start: { } start, End: { } end } && (edit.IsAllDay || edit.Zone == Zone))
        {
            // The form of a series shows its first occurrence. What is on the screen moves by the same time of day.
            var before = CalendarItem.From(original);
            (startBy, endBy) = (DisplayOf(start) - before.Start, DisplayOf(end) - before.End);
        }

        var request = new EventChangeRequest(patch, Zone, edit.Scope, edit.Scope == "all" ? null : edit.OccurrenceKey,
            edit.Scope == "following" ? Guid.CreateVersion7() : null, exceptions, edit.StopsRepeating);
        var shown = original with { OccurrenceKey = edit.OccurrenceKey };
        return WriteAsync(new(edit.EventId, summary => IsInScope(summary, shown, edit.Scope) ? Preview(summary, patch, startBy, endBy) : summary), edit.Etag,
            async (attempt, etag) =>
            {
                try
                {
                    return await ChangeAsync(edit.EventId, request, overwrites ? null : etag, attempt);
                }
                catch (ApiException exception) when (exception.Problem is { Code: ProblemCodes.StateMismatch, Current.Event: { } now } && !edit.CollidesWith(now))
                {
                    return await ChangeAsync(edit.EventId, request, now.Summary.Etag, attempt);
                }
            });
    }

    public Task<EventResult> MoveAsync(EventMove move, string scope, string exceptions = "fail", bool overwrites = false)
    {
        var target = move.Item.Event;
        var (startBy, endBy) = (move.Start - move.Item.Start, move.End - move.Item.End);

        // One id for every attempt: that is how the server recognises a repeated split.
        Guid? newEventId = scope == "following" ? Guid.CreateVersion7() : null;
        return WriteAsync(new(target.EventId, summary => IsInScope(summary, target, scope) ? Preview(summary, new(), startBy, endBy) : summary), target.Etag, async (attempt, etag) =>
        {
            // One event gets exactly the place it was put to. A series keeps its own zone, because its other days follow that one.
            var isSeries = target.IsRecurring && scope != "this";
            var based = isSeries && scope == "all" ? (await _repository.GetEventAsync(target.EventId, null, Zone, _session.Lifetime)).Summary : target;
            var settled = ClockChanges.Settle(move.Start, move.End, Zone);
            var patch = isSeries || target.IsAllDay
                ? new EventPatch(EventTimes.Shift(based.Start, startBy, move.Start, Zone), EventTimes.Shift(based.End, endBy, move.End, Zone))
                : new EventPatch(EventTimes.At(settled.Start, Zone), EventTimes.At(settled.End, Zone));
            return await SendAsync(target, new(patch, Zone, scope, scope == "all" ? null : target.OccurrenceKey, newEventId, exceptions), overwrites, etag, attempt);
        });
    }

    public Task<EventResult> ChangeAsync(EventSummary target, EventPatch patch, string scope, bool overwrites = false)
    {
        Guid? newEventId = scope == "following" ? Guid.CreateVersion7() : null;
        return WriteAsync(new(target.EventId, summary => IsInScope(summary, target, scope) ? Preview(summary, patch, default, default) : summary), target.Etag, (attempt, etag) =>
            SendAsync(target, new(patch, Zone, scope, scope == "all" ? null : target.OccurrenceKey, newEventId), overwrites, etag, attempt));
    }

    /// <summary>Another version of the event is no reason to ask anybody if it still looks the same, for example because somebody has answered.</summary>
    private async Task<EventDetail?> SendAsync(EventSummary target, EventChangeRequest request, bool overwrites, string? etag, int attempt)
    {
        try
        {
            return await ChangeAsync(target.EventId, request, overwrites ? null : etag, attempt);
        }
        catch (ApiException exception) when (exception.Problem?.Code == ProblemCodes.StateMismatch)
        {
            if (await FindUnchangedAsync(target, etag) is not { } newer)
            {
                throw;
            }

            return await ChangeAsync(target.EventId, request, newer, attempt);
        }
    }

    public Task<EventResult> MoveToAsync(EventSummary target, Guid calendarId) =>
        WriteAsync(new(target.EventId, summary => summary with { CalendarId = calendarId }), target.Etag, async (_, _) =>
        {
            // At another server it is made anew, so it gets another id there.
            await _repository.MoveEventAsync(target.EventId, FindCalendar(calendarId)?.AccountId == target.AccountId ? new(calendarId) : new(calendarId, Guid.CreateVersion7(), Zone), _session.Lifetime);
            return null;
        });

    public Task<EventResult> DeleteAsync(EventSummary target, string scope) =>
        WriteAsync(new(target.EventId, summary => IsInScope(summary, target, scope) ? null : summary), target.Etag, async (attempt, etag) =>
        {
            try
            {
                await _repository.DeleteEventAsync(target.EventId, scope, scope == "all" ? null : target.OccurrenceKey, etag, _session.Lifetime);
            }
            catch (ApiException exception) when (attempt > 1 && exception.Problem?.Code == ProblemCodes.NotFound)
            {
                // The first attempt has worked, only its answer was lost.
            }
            catch (ApiException exception) when (exception.Problem?.Code == ProblemCodes.StateMismatch)
            {
                if (await FindUnchangedAsync(target, etag) is not { } newer)
                {
                    throw;
                }

                await _repository.DeleteEventAsync(target.EventId, scope, scope == "all" ? null : target.OccurrenceKey, newer, _session.Lifetime);
            }

            return null;
        });

    public Task<EventResult> RespondAsync(EventSummary target, string response, bool isSeries, MailAddress? delegateTo = null) =>
        WriteAsync(new(target.EventId, summary => IsInScope(summary, target, isSeries ? "all" : "this")
                ? response == "declined" && !_showsDeclined ? null : summary with { MyResponse = response }
                : summary), target.Etag,
            async (_, _) => (await _repository.RespondAsync(target.EventId, new(response, Zone, isSeries ? null : target.OccurrenceKey, delegateTo is null ? null : new(delegateTo.Address, delegateTo.Name)), _session.Lifetime)).Event);

    /// <summary>The answer to a change that is repeated after a lost answer: whether the event already looks as wanted.</summary>
    private static bool Shows(EventDetail current, EventPatch patch) =>
        (patch.Title is null || patch.Title == current.Summary.Title)
        && (patch.ShowAs is null || patch.ShowAs == current.Summary.ShowAs)
        && (patch.Classification is null || patch.Classification == current.Summary.Classification)
        && (patch.Start is null || (patch.Start.Local, patch.Start.Date) == (current.Summary.Start.Local, current.Summary.Start.Date))
        && (patch.End is null || (patch.End.Local, patch.End.Date) == (current.Summary.End.Local, current.Summary.End.Date));

    private static bool IsInScope(EventSummary summary, EventSummary target, string scope) => summary.EventId == target.EventId && scope switch
    {
        "this" => summary.OccurrenceKey == target.OccurrenceKey,
        "following" => string.CompareOrdinal(summary.OccurrenceKey, target.OccurrenceKey) >= 0,
        _ => true
    };

    private static EventSummary Preview(EventSummary summary, EventPatch patch, TimeSpan startBy, TimeSpan endBy) => summary with
    {
        Title = patch.Title ?? summary.Title,
        Location = patch.Location ?? summary.Location,
        ShowAs = patch.ShowAs ?? summary.ShowAs,
        Classification = patch.Classification ?? summary.Classification,
        IsAllDay = patch.Start is { } start ? start.Kind == "date" : summary.IsAllDay,
        DisplayStart = CalendarItem.Print(CalendarItem.Parse(summary.DisplayStart) + startBy),
        DisplayEnd = CalendarItem.Print(CalendarItem.Parse(summary.DisplayEnd) + endBy)
    };

    private static DateTime DisplayOf(EventTime time) => time.Date is { } date ? date.ToDateTime(TimeOnly.MinValue) : CalendarItem.Parse(time.Local!);

    private static IEnumerable<DateOnly> MonthsOf(DateOnly start, DateOnly end)
    {
        for (var month = new DateOnly(start.Year, start.Month, 1); month < end; month = month.AddMonths(1))
        {
            yield return month;
        }
    }

    private EventSummary? Guess(Guid eventId, Guid calendarId, EventDraft draft)
    {
        if (FindCalendar(calendarId) is not { } calendar || (draft.Start.Kind == "zoned" && draft.Start.Zone != Zone))
        {
            return null;
        }

        return new(eventId, OccurrenceKey: null, calendarId, calendar.AccountId, "single", draft.Title ?? "", draft.Location, draft.Start, draft.End,
            CalendarItem.Print(DisplayOf(draft.Start)), CalendarItem.Print(DisplayOf(draft.End)), draft.Start.Kind == "date", draft.ShowAs ?? "busy", draft.Classification,
            "confirmed", IsRecurring: draft.Recurrence is not null, IsOrganizer: false, Organizer: null, MyResponse: null, HasAttendees: draft.Attendees is not null,
            HasReminder: draft.Reminders is not null, HasAttachments: false, [], JoinUrl: null, CanEdit: false, CanRespond: false, Etag: "");
    }

    private async Task<EventDetail?> ChangeAsync(Guid eventId, EventChangeRequest request, string? etag, int attempt)
    {
        try
        {
            var answer = await _repository.ChangeEventAsync(eventId, request, etag, _session.Lifetime);
            return answer.Following ?? answer.Event;
        }
        catch (ApiException exception) when (attempt > 1 && exception.Problem is { Code: ProblemCodes.StateMismatch, Current.Event: { } current } && Shows(current, request.Set))
        {
            return current;
        }
    }

    /// <param name="seen">The version the person was looking at. Null for a new event.</param>
    /// <param name="send">Gets the number of the attempt and the version to name.</param>
    private async Task<EventResult> WriteAsync(PendingChange change, string? seen, Func<int, string?, Task<EventDetail?>> send)
    {
        var previous = _writing.GetValueOrDefault(change.EventId, Task.CompletedTask);
        var done = new TaskCompletionSource();
        _writing[change.EventId] = done.Task;
        _pending.Add(change);
        Notify();
        try
        {
            await previous;
            while (seen is not null && _renewed.TryGetValue((change.EventId, seen), out var newer))
            {
                seen = newer;
            }

            var stored = await RepeatAsync(attempt => send(attempt, seen));
            await ReloadAsync();
            if (seen is not null && VersionOf(change.EventId, stored) is { } now && now != seen)
            {
                _renewed[(change.EventId, seen)] = now;
            }

            return new(stored);
        }
        catch (ApiException exception)
        {
            _session.EndIfRefused(exception);
            if (exception.Problem?.Code is ProblemCodes.StateMismatch or ProblemCodes.NotFound)
            {
                await ReloadAsync();
            }

            var problem = exception.Problem;
            return new(Code: problem?.Code ?? EventResult.NoAnswer, Detail: problem?.Detail, Count: problem?.Count ?? 0, Current: problem?.Current?.Event);
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            return new(Code: EventResult.NoAnswer);
        }
        finally
        {
            _pending.Remove(change);
            if (_writing.GetValueOrDefault(change.EventId) == done.Task)
            {
                _writing.Remove(change.EventId);
            }

            Notify();

            // Last, because whatever waits for this goes on right here.
            done.SetResult();
        }
    }

    /// <summary>
    /// After a refusal because of a newer version: that version, if the event still looks as the person saw it. The calendar server makes
    /// new versions of a meeting by itself, for example when somebody answers.
    /// </summary>
    private async Task<string?> FindUnchangedAsync(EventSummary seen, string? etag)
    {
        await ReloadAsync();
        return _months.Values.SelectMany(month => month.Items).Select(item => item.Event).FirstOrDefault(now => now.EventId == seen.EventId && now.OccurrenceKey == seen.OccurrenceKey) is { } found
            && found.Etag != etag && Look(found) == Look(seen) ? found.Etag : null;

        static (string, string, string, string?, string, string, string) Look(EventSummary item) =>
            (item.DisplayStart, item.DisplayEnd, item.Title, item.Location, item.ShowAs, item.Status, item.Classification);
    }

    /// <summary>The version after a change: as it was answered, or as it was read again where the answer says nothing.</summary>
    private string? VersionOf(Guid eventId, EventDetail? stored) => stored?.Summary is { } summary && summary.EventId == eventId ? summary.Etag
        : _months.Values.SelectMany(month => month.Items).FirstOrDefault(item => item.Event.EventId == eventId)?.Event.Etag;

    /// <summary>Without an answer nobody knows whether the change was stored. All of these requests can be repeated.</summary>
    private async Task<EventDetail?> RepeatAsync(Func<int, Task<EventDetail?>> send)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await send(attempt);
            }
            catch (HttpRequestException exception) when (exception is not ApiException && attempt < Attempts)
            {
                await Task.Delay(TimeSpan.FromSeconds(attempt * 2), _clock, _session.Lifetime);
            }
        }
    }

    /// <summary>What goes wrong is told where the address was entered, not at the list.</summary>
    private async Task<string?> TryChangeSourcesAsync(Func<Task> change)
    {
        try
        {
            await change();
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            _session.EndIfRefused(exception);
            return (exception as ApiException)?.Problem?.Code ?? EventResult.NoAnswer;
        }

        await LoadCalendarsAsync();
        return null;
    }

    private async Task LoadCalendarsAsync()
    {
        try
        {
            var answer = await _repository.ListAsync(_session.Lifetime);
            var wereVisible = Calendars.Where(calendar => calendar.IsVisible).Select(calendar => calendar.Id).ToHashSet();
            (Accounts, Sources) = (answer.Accounts, answer.Sources);
            Calendars = Order(answer.Items.Where(calendar => calendar.HoldsEvents));
            (HasCalendars, HasListError) = (true, false);
            Notify();
            if (_months.Count > 0 && Calendars.Any(calendar => calendar.IsVisible && !wereVisible.Contains(calendar.Id)))
            {
                await ReloadAsync();
            }
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            ReportListError(exception);
        }
    }

    private async Task ReadAsync(IEnumerable<DateOnly> months)
    {
        Task[] reads = [.. months.Where(month => _months.GetValueOrDefault(month) is null or { IsStale: true }).ToArray().Select(ReadAsync)];
        if (reads.Length > 0)
        {
            Notify();
            await Task.WhenAll(reads);
        }
    }

    private async Task ReadAsync(DateOnly start)
    {
        var month = _months.TryGetValue(start, out var known) ? known : _months[start] = new();
        var end = start.AddMonths(1);
        var number = ++month.Asked;
        month.Running++;
        month.IsStale = false;
        month.LastVisit = _visits;
        try
        {
            var answer = await _repository.QueryEventsAsync(
                new(EventTimes.Before(start), EventTimes.After(end), Zone, IncludeDeclined: _showsDeclined), _session.Lifetime);
            if (number > month.Answered)
            {
                // The question had a day to spare on both sides, so that it is right in every zone.
                var (from, to) = (CalendarItem.Print(start.ToDateTime(TimeOnly.MinValue)), CalendarItem.Print(end.ToDateTime(TimeOnly.MinValue)));
                month.Answered = number;
                month.Items = [.. answer.Items.Where(item => string.CompareOrdinal(item.DisplayStart, to) < 0
                    && (string.CompareOrdinal(item.DisplayEnd, from) > 0 || string.CompareOrdinal(item.DisplayStart, from) >= 0)).Select(item => CalendarItem.From(item))];
                (month.HasFailed, month.IsTruncated) = (false, answer.IsTruncated);
            }
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            _session.EndIfRefused(exception);
            if (number == month.Asked)
            {
                (month.HasFailed, month.IsStale) = (true, true);
            }
        }
        finally
        {
            month.Running--;
            Notify();
        }
    }

    /// <summary>If nobody goes further at once, the next step is likely to lead to one of the neighbours.</summary>
    private async Task PrefetchAsync(int visit)
    {
        await Task.Delay(PrefetchDelay, _clock, _session.Lifetime).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext);
        if (visit == _visits && !_session.Lifetime.IsCancellationRequested)
        {
            var length = _shown.End.DayNumber - _shown.Start.DayNumber;
            await ReadAsync(MonthsOf(_shown.Start.AddDays(-length), _shown.End.AddDays(length)));
            Trim();
        }
    }

    private IEnumerable<DateOnly> ShownMonths() => MonthsOf(_shown.Start, _shown.End);

    private void MarkStale(IReadOnlyList<Guid>? calendarIds)
    {
        foreach (var month in _months.Values)
        {
            // An event can also have come from another month, so the names of the calendars only tell whether anything matters.
            month.IsStale |= calendarIds is null || calendarIds.Any(id => FindCalendar(id) is null or { IsVisible: true });
        }
    }

    private void Trim()
    {
        foreach (var month in _months.OrderByDescending(entry => entry.Value.LastVisit).Skip(MaxMonths).Select(entry => entry.Key).Except(ShownMonths()).ToArray())
        {
            _months.Remove(month);
        }
    }

    private void Follow(ChangeEvent change)
    {
        if (!HasCalendars)
        {
            return;
        }

        if (change.Type == StateTypes.Calendar)
        {
            _ = LoadCalendarsAsync();
        }
        else if (change.Type == StateTypes.Event)
        {
            MarkStale(change.ContainerIds);
            _ = SettleAsync();
        }
    }

    private async Task SettleAsync()
    {
        if (_isSettling)
        {
            return;
        }

        _isSettling = true;
        await Task.Delay(SettleTime, _clock, _session.Lifetime).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext);
        _isSettling = false;
        if (!_session.Lifetime.IsCancellationRequested)
        {
            await ReadAsync(ShownMonths());
        }
    }

    private CalendarItem[] Project(DateOnly start, DateOnly end)
    {
        var ranks = Calendars.Index().Where(entry => entry.Item.IsVisible).ToDictionary(entry => entry.Item.Id, entry => entry.Index);
        var (from, to) = (start.ToDateTime(TimeOnly.MinValue), end.ToDateTime(TimeOnly.MinValue));
        var confirmed = MonthsOf(start, end).SelectMany(month => _months.GetValueOrDefault(month)?.Items ?? []).DistinctBy(item => item.Key).ToArray();
        var known = confirmed.Select(item => item.Event.EventId).ToHashSet();
        var added = _pending.Select(change => change.Added).OfType<EventSummary>().Where(item => !known.Contains(item.EventId)).Select(item => CalendarItem.From(item, isPending: true));
        var items = new List<CalendarItem>();
        foreach (var original in confirmed.Concat(added))
        {
            EventSummary? changed = original.Event;
            foreach (var change in _pending.Where(change => change.EventId == original.Event.EventId))
            {
                changed = changed is null ? null : change.Apply(changed);
            }

            if (changed is not null && ranks.TryGetValue(changed.CalendarId, out var rank))
            {
                items.Add(changed != original.Event ? CalendarItem.From(changed, rank, isPending: true) : original.Rank == rank ? original : original with { Rank = rank });
            }
        }

        return [.. items.Where(item => item.Start < to && (item.End > from || item.Start >= from)).Order(Comparer<CalendarItem>.Create(CalendarItem.Compare))];
    }

    /// <summary>Each account has its own order, and the accounts stand one below the other.</summary>
    private IReadOnlyList<CalendarSummary> Order(IEnumerable<CalendarSummary> calendars)
    {
        var accounts = Accounts.Select(account => account.AccountId).ToList();
        return [.. calendars.OrderBy(calendar => accounts.IndexOf(calendar.AccountId)).ThenBy(calendar => calendar.SortOrder)];
    }

    private void Replace(CalendarSummary calendar)
    {
        Calendars = Order(Calendars.Select(other => other.Id == calendar.Id ? calendar : other));
        Notify();
    }

    private void ReportListError(Exception exception)
    {
        HasListError = true;
        _session.EndIfRefused(exception);
        Notify();
    }

    private void Notify()
    {
        _items = null;
        Changed?.Invoke();
    }

    private void Clear()
    {
        (Seed, Filter) = (null, new());
        (Calendars, Accounts, Sources, HasCalendars, _shown) = ([], [], [], false, default);
        _months.Clear();
        _pending.Clear();
        _renewed.Clear();
        _items = null;
    }

    /// <summary>What was read of one month.</summary>
    private sealed class Month
    {
        /// <summary>Kept with their times worked out, because the screen asks for them again and again.</summary>
        public IReadOnlyList<CalendarItem> Items { get; set; } = [];
        public bool IsStale { get; set; }
        public bool HasFailed { get; set; }
        public bool IsTruncated { get; set; }

        /// <summary>Questions are numbered, so that a slow answer cannot replace a newer one.</summary>
        public int Asked { get; set; }
        public int Answered { get; set; }
        public int Running { get; set; }
        public int LastVisit { get; set; }
    }

    /// <param name="Apply">Returns the same object if it is not concerned, or null if the event disappears.</param>
    /// <param name="Added">An event the server does not know yet.</param>
    private sealed record PendingChange(Guid EventId, Func<EventSummary, EventSummary?> Apply, EventSummary? Added = null);
}
