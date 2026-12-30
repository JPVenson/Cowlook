using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services.Calendars;

/// <summary>What the form for an event holds until it is saved (specs/ui-05, section 8).</summary>
public sealed class EventEdit
{
    private static readonly TimeSpan DefaultLength = TimeSpan.FromMinutes(30);

    private readonly EventDetail? _original;
    private readonly string _zoneBefore;
    private const string Display = "display", Mail = "email";
    private readonly int? _defaultReminder;
    private readonly Moment _before;
    private readonly int? _reminderBefore, _mailBefore;
    private TimeOnly _lastStart, _lastEnd;
    private bool _hasOwnShowAs, _hasOwnReminder;

    private EventEdit(Guid eventId, Guid calendarId, string scope, EventDetail? original, Moment moment, string zone, int? defaultReminder)
    {
        (EventId, CalendarId, Scope, _original, Zone, _defaultReminder) = (eventId, calendarId, scope, original, zone, defaultReminder);
        (IsAllDay, StartDate, StartTime, EndDate, EndTime) = moment;
        (_lastStart, _lastEnd) = (StartTime, EndTime);
        ShowAs = original?.Summary.ShowAs ?? (moment.IsAllDay ? "free" : "busy");
        Reminder = original is null ? moment.IsAllDay ? null : defaultReminder : Shown(Display)?.MinutesBefore;
        MailReminder = Shown(Mail)?.MinutesBefore;
        Title = original?.Summary.Title ?? "";
        Location = original?.Summary.Location ?? "";
        Description = original?.Description ?? "";
        IsPrivate = original?.Summary.Classification is "private" or "confidential";
        Recurrence = original?.Recurrence;
        Categories = original?.Summary.Categories ?? [];
        JoinUrl = original?.Summary.JoinUrl;
        Links = LinksOf(original);
        Files = [.. original?.Attachments.Where(file => file.Link is null) ?? []];
        Required = People("required");
        Optional = People("optional");
        Rooms = RoomsOf(original);
        (_zoneBefore, _before, _reminderBefore, _mailBefore) = (zone, moment, Reminder, MailReminder);
    }

    public Guid EventId { get; }

    public Guid CalendarId { get; set; }

    /// <summary>One occurrence cannot live in another calendar than its series.</summary>
    public bool CanChangeCalendar => Scope == "all";

    /// <summary>The event has to be moved as well, which is a request of its own.</summary>
    public bool ChangesCalendar => !IsNew && CalendarId != _original!.Summary.CalendarId;

    /// <summary>There is something to store beside the calendar.</summary>
    public bool ChangesEvent => StopsRepeating || ToPatch() != new EventPatch();

    /// <summary><c>all</c>, <c>this</c> or <c>following</c>.</summary>
    public string Scope { get; }
    public string? OccurrenceKey => _original?.Summary.OccurrenceKey;

    /// <summary>The version the person looks at.</summary>
    public string? Etag => _original?.Summary.Etag;
    public EventSummary? Original => _original?.Summary;

    /// <summary>When the event is as it is stored, or null for a new one.</summary>
    public (DateTime Start, DateTime End, string Zone)? StoredTimes => IsNew ? null
        : _before.IsAllDay ? (_before.StartDate.ToDateTime(TimeOnly.MinValue), _before.EndDate.AddDays(1).ToDateTime(TimeOnly.MinValue), _zoneBefore)
        : (_before.StartDate.ToDateTime(_before.StartTime), _before.EndDate.ToDateTime(_before.EndTime), _zoneBefore);
    public bool IsNew => _original is null;
    public string Title { get; set; }
    public string Location { get; set; }
    public string Description { get; set; }
    public bool IsAllDay { get; private set; }
    public DateOnly StartDate { get; private set; }
    public TimeOnly StartTime { get; private set; }

    /// <summary>For whole days the last one of them, as people say it.</summary>
    public DateOnly EndDate { get; set; }
    public TimeOnly EndTime { get; set; }

    /// <summary>The IANA id both times are meant in.</summary>
    public string Zone { get; set; }
    public string ShowAs { get; private set; }

    /// <summary>Minutes before the start, or before midnight of a whole day. Null for none.</summary>
    public int? Reminder { get; private set; }

    /// <summary>The same for a mail the calendar server sends to the person.</summary>
    public int? MailReminder { get; set; }

    /// <summary>What another program made and the form cannot show. It stays.</summary>
    public IReadOnlyList<ReminderSummary> OtherReminders => [.. _original?.Reminders.Where(reminder => reminder != Shown(Display) && reminder != Shown(Mail)) ?? []];
    public bool IsPrivate { get; set; }

    /// <summary>Names, because calendars know no others.</summary>
    public IReadOnlyList<string> Categories { get; set; }

    /// <summary>Where people meet online.</summary>
    public string? JoinUrl { get; private set; }
    public IReadOnlyList<EventLink> Links { get; set; }

    /// <summary>Files inside of the event. Another program has put them there, and they stay.</summary>
    public IReadOnlyList<EventAttachment> Files { get; private init; }
    public Recurrence? Recurrence { get; set; }
    public IReadOnlyList<MailAddress> Required { get; set; }
    public IReadOnlyList<MailAddress> Optional { get; set; }

    /// <summary>Rooms and things that are booked with the event. They answer by themselves.</summary>
    public IReadOnlyList<BookableRoom> Rooms { get; private set; }

    /// <summary>Somebody gets an invitation.</summary>
    public bool HasPeople => Required.Count + Optional.Count > 0;
    public bool HasAttendees => HasPeople || Rooms.Count > 0;

    /// <summary>Books it or gives it back. The first one is where the event is, unless somebody has said something else.</summary>
    public void SetRoom(BookableRoom room, bool isWanted)
    {
        Rooms = [.. Rooms.Where(known => !known.Address.Equals(room.Address, StringComparison.OrdinalIgnoreCase)), .. isWanted ? new[] { room } : []];
        if (room.Kind == "room")
        {
            Location = isWanted && Location.Trim().Length == 0 ? room.Name : !isWanted && Location == room.Name ? Rooms.FirstOrDefault(known => known.Kind == "room")?.Name ?? "" : Location;
        }
    }

    /// <summary>One occurrence has no rule of its own.</summary>
    public bool CanRepeat => Scope != "this" && (_original?.CanEditSeries ?? true);
    public bool IsEndValid => IsAllDay ? EndDate >= StartDate : EndDate.ToDateTime(EndTime) > StartDate.ToDateTime(StartTime);
    public bool IsValid => IsEndValid && (Recurrence?.Until is not { } until || until >= StartDate);
    public bool StopsRepeating => _original?.Recurrence is not null && CanRepeat && Recurrence is null;
    public bool HasChanges => IsNew
        ? JoinUrl is not null || Links.Count > 0 || Title.Trim().Length > 0 || Location.Trim().Length > 0 || Description.Trim().Length > 0 || HasAttendees
        : ChangesCalendar || ChangesEvent;

    /// <summary>Only the time of day is different, so occurrences that were changed can follow.</summary>
    public bool CanShift => !IsNew && StartDate == _before.StartDate && IsAllDay == _before.IsAllDay && ToPatch().Recurrence is null && !StopsRepeating;

    /// <param name="end">Exclusive.</param>
    /// <param name="defaultReminder">For events with a time. Whole days get none.</param>
    public static EventEdit Create(Guid calendarId, DateTime start, DateTime end, bool isAllDay, string zone, int? defaultReminder) =>
        new(Guid.CreateVersion7(), calendarId, "all", original: null, isAllDay
            ? new(true, DateOnly.FromDateTime(start), new(8, 0), DateOnly.FromDateTime(end > start ? end.AddDays(-1) : start), new(8, 30))
            : new(false, DateOnly.FromDateTime(start), TimeOnly.FromDateTime(start), DateOnly.FromDateTime(end), TimeOnly.FromDateTime(end)), zone, defaultReminder);

    /// <param name="detail">One occurrence for <c>this</c> and <c>following</c>, the series itself for <c>all</c>.</param>
    /// <param name="zone">The display zone, for times that have no zone of their own.</param>
    public static EventEdit Open(EventDetail detail, string scope, string zone, int? defaultReminder)
    {
        var summary = detail.Summary;
        if (summary is { IsAllDay: true, Start.Date: { } first, End.Date: { } end })
        {
            return new(summary.EventId, summary.CalendarId, scope, detail,
                new(true, first, new(8, 0), end > first ? end.AddDays(-1) : first, new(8, 30)), zone, defaultReminder);
        }

        var hasOwnZone = summary.Start is { Kind: "zoned", Local: not null, Zone: not null } && summary.End is { Kind: "zoned", Local: not null } && summary.Start.Zone == summary.End.Zone;
        var (from, to) = hasOwnZone
            ? (CalendarItem.Parse(summary.Start.Local!), CalendarItem.Parse(summary.End.Local!))
            : (CalendarItem.Parse(summary.DisplayStart), CalendarItem.Parse(summary.DisplayEnd));
        return new(summary.EventId, summary.CalendarId, scope, detail,
            new(false, DateOnly.FromDateTime(from), TimeOnly.FromDateTime(from), DateOnly.FromDateTime(to), TimeOnly.FromDateTime(to)),
            hasOwnZone ? summary.Start.Zone! : zone, defaultReminder);
    }

    /// <summary>A new event that is like another one, or like one occurrence of a series. It does not repeat.</summary>
    /// <param name="keepsPeople">Whoever only takes part makes a copy for themselves.</param>
    public static EventEdit Duplicate(EventDetail detail, Guid calendarId, bool keepsPeople, string zone, int? defaultReminder)
    {
        var seen = Open(detail, "this", zone, defaultReminder);
        return new(Guid.CreateVersion7(), calendarId, "all", original: null, seen._before, seen.Zone, defaultReminder)
        {
            Title = seen.Title, Location = seen.Location, Description = seen.Description, IsPrivate = seen.IsPrivate, ShowAs = seen.ShowAs, Reminder = seen.Reminder, MailReminder = seen.MailReminder,
            Categories = seen.Categories, JoinUrl = seen.JoinUrl, Links = seen.Links,
            Required = keepsPeople ? seen.Required : [], Optional = keepsPeople ? seen.Optional : [], Rooms = keepsPeople ? seen.Rooms : [], _hasOwnShowAs = true, _hasOwnReminder = true
        };
    }

    /// <summary>Moves the event as a drag does.</summary>
    public void Shift(TimeSpan by)
    {
        var (start, end) = (StartDate.ToDateTime(StartTime) + by, EndDate.ToDateTime(EndTime) + by);
        (StartDate, StartTime, EndDate, EndTime) = (DateOnly.FromDateTime(start), TimeOnly.FromDateTime(start), DateOnly.FromDateTime(end), TimeOnly.FromDateTime(end));
    }

    /// <summary>Moves the end by the same amount, and with it whatever of the repetition followed from the date.</summary>
    public void MoveStart(DateOnly date, TimeOnly time, DayOfWeek firstDay)
    {
        var by = date.ToDateTime(time) - StartDate.ToDateTime(StartTime);
        var end = EndDate.ToDateTime(EndTime) + by;
        if (Recurrence is { Pattern: { } pattern } && date != StartDate)
        {
            var until = Recurrence.Until is { } last && last < date ? date : Recurrence.Until;
            Recurrence = Recurrence with { Pattern = RecurrencePatterns.Follow(pattern, StartDate, date, firstDay), Until = until };
        }

        (StartDate, StartTime, EndDate, EndTime) = (date, time, DateOnly.FromDateTime(end), TimeOnly.FromDateTime(end));
    }

    /// <summary>The usual values for whole days differ. They change as well, unless the person has chosen them.</summary>
    public void SetAllDay(bool isAllDay)
    {
        if (isAllDay == IsAllDay)
        {
            return;
        }

        if (isAllDay)
        {
            (_lastStart, _lastEnd) = (StartTime, EndTime);
        }

        IsAllDay = isAllDay;
        (StartTime, EndTime) = (_lastStart, _lastEnd);
        if (!isAllDay && EndDate.ToDateTime(EndTime) <= StartDate.ToDateTime(StartTime))
        {
            var end = StartDate.ToDateTime(StartTime) + DefaultLength;
            (EndDate, EndTime) = (DateOnly.FromDateTime(end), TimeOnly.FromDateTime(end));
        }

        ShowAs = _hasOwnShowAs ? ShowAs : isAllDay ? "free" : "busy";
        Reminder = _hasOwnReminder ? Reminder : isAllDay ? null : _defaultReminder;
    }

    public void SetShowAs(string value) => (ShowAs, _hasOwnShowAs) = (value, true);

    public void SetReminder(int? minutes) => (Reminder, _hasOwnReminder) = (minutes, true);

    /// <summary>The address is the place too, if there is none yet, because many programs show nothing else.</summary>
    /// <param name="address">Null takes it away.</param>
    public void SetMeeting(string? address)
    {
        Location = address is null ? Location == JoinUrl ? "" : Location : Location.Trim().Length == 0 ? address : Location;
        JoinUrl = address;
    }

    public EventDraft ToDraft() => new(
        StartTimeOf(), EndTimeOf(), TextOrNull(Title), TextOrNull(Location), TextOrNull(Description), ShowAs, IsPrivate ? "private" : "normal",
        Categories: Categories.Count > 0 ? Categories : null, JoinUrl: JoinUrl, Links: Links.Count > 0 ? Links : null, Reminders: Written() is { Count: > 0 } reminders ? reminders : null, Recurrence: Recurrence, Attendees: HasAttendees ? Attendees() : null);

    /// <summary>Only what is different, so that everything another program has changed meanwhile survives.</summary>
    public EventPatch ToPatch()
    {
        var original = _original ?? throw new InvalidOperationException("A new event has nothing to compare with.");
        var hasMoved = new Moment(IsAllDay, StartDate, IsAllDay ? _before.StartTime : StartTime, EndDate, IsAllDay ? _before.EndTime : EndTime) != _before
            || (!IsAllDay && Zone != _zoneBefore);
        var hasOtherPeople = !SamePeople(Required, People("required")) || !SamePeople(Optional, People("optional"))
            || !Rooms.Select(room => room.Address).SequenceEqual(RoomsOf(original).Select(room => room.Address), StringComparer.OrdinalIgnoreCase);
        return new(
            hasMoved ? StartTimeOf() : null,
            hasMoved ? EndTimeOf() : null,
            Changed(Title, original.Summary.Title),
            Changed(Location, original.Summary.Location),
            Changed(Description, original.Description),
            ShowAs == original.Summary.ShowAs ? null : ShowAs,
            IsPrivate == (original.Summary.Classification is "private" or "confidential") ? null : IsPrivate ? "private" : "normal",
            Categories: Categories.SequenceEqual(original.Summary.Categories, StringComparer.Ordinal) ? null : Categories,
            JoinUrl: JoinUrl == original.Summary.JoinUrl ? null : JoinUrl ?? "",
            Links: Links.SequenceEqual(LinksOf(original)) ? null : Links,
            Reminders: (Reminder, MailReminder) == (_reminderBefore, _mailBefore) ? null : [.. OtherReminders.Select(other => new ReminderDraft(other.Key)), .. Written()],
            Recurrence: !CanRepeat || Recurrence is null || IsSame(Recurrence, original.Recurrence) ? null : Recurrence,
            Attendees: hasOtherPeople ? Attendees() : null);
    }

    /// <summary>
    /// Whether somebody else has meanwhile changed one of the fields that are changed here. An attendee who has answered, for example,
    /// makes a new version of the event as well, but is nothing to ask about.
    /// </summary>
    public bool CollidesWith(EventDetail now)
    {
        var (patch, old) = (ToPatch(), _original!);
        return (patch.Start is not null && (old.Summary.Start, old.Summary.End) != (now.Summary.Start, now.Summary.End))
            || (patch.Title is not null && old.Summary.Title != now.Summary.Title)
            || (patch.Location is not null && old.Summary.Location != now.Summary.Location)
            || (patch.Description is not null && old.Description != now.Description)
            || (patch.ShowAs is not null && old.Summary.ShowAs != now.Summary.ShowAs)
            || (patch.Classification is not null && old.Summary.Classification != now.Summary.Classification)
            || (patch.Categories is not null && !old.Summary.Categories.SequenceEqual(now.Summary.Categories, StringComparer.Ordinal))
            || (patch.JoinUrl is not null && old.Summary.JoinUrl != now.Summary.JoinUrl)
            || (patch.Links is not null && !LinksOf(old).SequenceEqual(LinksOf(now)))
            || (patch.Reminders is not null && !old.Reminders.SequenceEqual(now.Reminders))
            || (patch.Attendees is not null && !old.Attendees.Select(person => (person.Address, person.Role)).SequenceEqual(now.Attendees.Select(person => (person.Address, person.Role))))
            || ((patch.Recurrence is not null || StopsRepeating) && (old.Recurrence is null ? now.Recurrence is not null : !IsSame(old.Recurrence, now.Recurrence)));
    }

    /// <summary>The first one of its kind that the form can offer.</summary>
    private ReminderSummary? Shown(string action) => _original?.Reminders.FirstOrDefault(reminder => reminder.Action == action && reminder is { MinutesBefore: not null, FromEnd: false });

    /// <summary>The two of the form. One that has not changed stays exactly as it is.</summary>
    private IReadOnlyList<ReminderDraft> Written() => [.. new[] { (Action: Display, Now: Reminder, Before: _reminderBefore), (Action: Mail, Now: MailReminder, Before: _mailBefore) }
        .Where(entry => entry.Now is not null).Select(entry => entry.Now == entry.Before && Shown(entry.Action) is { } same ? new ReminderDraft(same.Key) : new ReminderDraft(MinutesBefore: entry.Now, Action: entry.Action))];

    private static IReadOnlyList<EventLink> LinksOf(EventDetail? detail) => [.. detail?.Attachments.Where(file => file.Link is not null).Select(file => new EventLink(file.Link!, file.Name)) ?? []];

    private static string? TextOrNull(string text) => text.Trim() is { Length: > 0 } trimmed ? trimmed : null;

    private static string? Changed(string text, string? before) => text.Trim() == (before ?? "").Trim() ? null : text.Trim();

    private static bool SamePeople(IReadOnlyList<MailAddress> left, IReadOnlyList<MailAddress> right) =>
        left.Select(person => person.Address).SequenceEqual(right.Select(person => person.Address), StringComparer.OrdinalIgnoreCase);

    private static bool IsSame(Recurrence left, Recurrence? right) => right is not null && left.Until == right.Until && left.Count == right.Count
        && (left.Pattern, right.Pattern) switch
        {
            (null, null) => true,
            ({ } one, { } other) => one with { DaysOfWeek = null } == other with { DaysOfWeek = null }
                && (one.DaysOfWeek ?? []).ToHashSet(StringComparer.Ordinal).SetEquals(other.DaysOfWeek ?? []),
            _ => false
        };


    // The zone may have changed since the times were typed, and a drag knows nothing of clocks.
    private (DateTime Start, DateTime End) Settled => ClockChanges.Settle(StartDate.ToDateTime(StartTime), EndDate.ToDateTime(EndTime), Zone);

    private EventTime StartTimeOf() => IsAllDay ? EventTimes.On(StartDate) : EventTimes.At(Settled.Start, Zone);

    private EventTime EndTimeOf() => IsAllDay ? EventTimes.On(EndDate.AddDays(1)) : EventTimes.At(Settled.End, Zone);

    private IReadOnlyList<MailAddress> People(string role) =>
        [.. _original?.Attendees.Where(attendee => !attendee.IsMe && !IsRoom(attendee) && attendee.Role == "required" == (role == "required"))
            .Select(attendee => new MailAddress(attendee.Name, attendee.Address)) ?? []];

    private AttendeeDraft[] Attendees() =>
        [.. Required.Select(person => new AttendeeDraft(person.Address, person.Name)), .. Optional.Select(person => new AttendeeDraft(person.Address, person.Name, "optional")),
            .. Rooms.Select(room => new AttendeeDraft(room.Address, room.Name, Kind: room.Kind))];

    private static bool IsRoom(AttendeeSummary attendee) => attendee.Kind is "room" or "resource";

    private static IReadOnlyList<BookableRoom> RoomsOf(EventDetail? detail) =>
        [.. detail?.Attendees.Where(IsRoom).Select(room => new BookableRoom(room.Address, room.Name ?? room.Address, room.Kind)) ?? []];

    private sealed record Moment(bool IsAllDay, DateOnly StartDate, TimeOnly StartTime, DateOnly EndDate, TimeOnly EndTime);
}
