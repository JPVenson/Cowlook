using Cowlook.Contracts;
using Cowlook.Core.Repositories;
using NodaTime;
using NodaTime.Text;
using Model = Cowlook.Core.Calendar;

namespace Cowlook.Server.Services.Groupware;

/// <summary>From the contracts to the calendar model. What attributes cannot check is checked here.</summary>
internal static class GroupwareInput
{
    private static readonly LocalDateTimePattern Local = LocalDateTimePattern.CreateWithInvariantCulture(CalendarTimeDto.LocalFormat);

    public static DateTimeZone ToZone(string id, string pointer = "/zone") =>
        DateTimeZoneProviders.Tzdb.GetZoneOrNull(id) ?? throw GroupwareRefusedException.Invalid(pointer, "This is no IANA time zone.");

    public static Model.EventTime ToTime(EventTime time, string pointer)
    {
        switch (time.Kind)
        {
            case "date" when time.Date is { } date:
                return Model.EventTime.AllDay(new(date.Year, date.Month, date.Day));
            case "utc" when time.Utc is { } utc:
                return Model.EventTime.Utc(Instant.FromDateTimeOffset(utc));
            case "zoned" when time.Zone is { } zone && time.Local is { } text && Local.Parse(text) is { Success: true } local:
                return Model.EventTime.Zoned(local.Value, ToZone(zone, $"{pointer}/zone"));
            case "floating" when time.Local is { } text && Local.Parse(text) is { Success: true } local:
                return Model.EventTime.Floating(local.Value);
            default:
                throw GroupwareRefusedException.Invalid(pointer, "The members do not fit the kind of time.");
        }
    }

    /// <summary>The start and the end of an event.</summary>
    public static (Model.EventTime Start, Model.EventTime End) ToTimes(EventTime start, EventTime end, string pointer)
    {
        var times = (Start: ToTime(start, $"{pointer}/start"), End: ToTime(end, $"{pointer}/end"));
        var isDay = times.Start.Kind == Model.TimeKind.Date;
        if (isDay != (times.End.Kind == Model.TimeKind.Date) || (times.Start.Kind == Model.TimeKind.Floating) != (times.End.Kind == Model.TimeKind.Floating))
        {
            throw GroupwareRefusedException.Invalid($"{pointer}/end", "Start and end need the same kind of time.");
        }

        return (isDay ? times.End.Date <= times.Start.Date : times.End.CoarseInstant < times.Start.CoarseInstant)
            ? throw GroupwareRefusedException.Invalid($"{pointer}/end", "The end is before the start. The end of a whole day is the next day.")
            : times;
    }

    public static T ToValue<T>(string name)
        where T : struct, Enum => Enum.Parse<T>(name, ignoreCase: true);

    /// <param name="anchor">What minutes are counted from.</param>
    /// <param name="canMail">The calendar server sends reminders by mail.</param>
    public static IReadOnlyList<Model.ReminderDraft> ToReminders(IReadOnlyList<ReminderDraft> reminders, Model.ReminderAnchor anchor, string pointer, bool canMail = false) =>
        !canMail && reminders.Any(reminder => reminder.Action == "email") ? throw new GroupwareRefusedException(ProblemCodes.UnsupportedByAccount, "This server sends no reminders by mail.")
        : [.. reminders.Select((reminder, index) => reminder switch
        {
            { Key: { } key, MinutesBefore: null, At: null } => new Model.ReminderDraft(key, Duration.Zero),
            { Key: null, MinutesBefore: { } minutes, At: null } => new(null, Duration.FromMinutes(-minutes), anchor, Action: ActionOf(reminder)),
            { Key: null, MinutesBefore: null, At: { } at } => new(null, Duration.Zero, anchor, Instant.FromDateTimeOffset(at), ActionOf(reminder)),
            _ => throw GroupwareRefusedException.Invalid($"{pointer}/{index}", "Exactly one of key, minutesBefore and at is needed.")
        })];

    private static Model.ReminderAction ActionOf(ReminderDraft reminder) => reminder.Action == "email" ? Model.ReminderAction.Email : Model.ReminderAction.Display;

    public static Model.RecurrenceDraft ToRecurrence(Recurrence recurrence, string pointer)
    {
        if (recurrence.Pattern is not { } pattern)
        {
            throw GroupwareRefusedException.Invalid($"{pointer}/pattern", "A pattern is needed. Leave the recurrence out to keep the present one.");
        }

        if (recurrence is { Until: not null, Count: not null } || recurrence.Count is < 1 or > Model.RecurrenceRange.MaxCount)
        {
            throw GroupwareRefusedException.Invalid($"{pointer}/count", "Either a last day or a number from 1 to 999 is possible.");
        }

        var type = ToValue<Model.RecurrencePatternType>(pattern.Type);
        var days = (pattern.DaysOfWeek ?? []).Select((day, index) => Enum.TryParse<IsoDayOfWeek>(day, ignoreCase: true, out var value) && value != IsoDayOfWeek.None && !char.IsAsciiDigit(day[0])
            ? value
            : throw GroupwareRefusedException.Invalid($"{pointer}/pattern/daysOfWeek/{index}", "This is no day of the week.")).Distinct().ToList();
        var (needsDays, needsDate, needsMonth) = type switch
        {
            Model.RecurrencePatternType.Weekly => (true, false, false),
            Model.RecurrencePatternType.MonthlyOnDay => (false, true, false),
            Model.RecurrencePatternType.MonthlyOnWeekday => (true, false, false),
            Model.RecurrencePatternType.YearlyOnDate => (false, true, true),
            Model.RecurrencePatternType.YearlyOnWeekday => (true, false, true),
            _ => (false, false, false)
        };
        var isOnWeekday = type is Model.RecurrencePatternType.MonthlyOnWeekday or Model.RecurrencePatternType.YearlyOnWeekday;
        var missing = needsDays && days.Count == 0 || isOnWeekday && days.Count != 1 ? "daysOfWeek"
            : needsDate && pattern.DayOfMonth is null ? "dayOfMonth"
            : needsMonth && pattern.Month is null ? "month"
            : isOnWeekday && pattern.Position is null ? "position" : null;
        if (missing is not null)
        {
            throw GroupwareRefusedException.Invalid($"{pointer}/pattern/{missing}", "This type of pattern needs the member.");
        }

        return new(new(type, pattern.Interval)
        {
            DaysOfWeek = needsDays ? days : [],
            FirstDayOfWeek = pattern.FirstDayOfWeek is { } first ? ToValue<IsoDayOfWeek>(first) : IsoDayOfWeek.Monday,
            DayOfMonth = needsDate ? pattern.DayOfMonth : null,
            Month = needsMonth ? pattern.Month : null,
            Position = isOnWeekday ? ToValue<Model.WeekPosition>(pattern.Position!) : null
        }, new(recurrence.Until is { } until ? new LocalDate(until.Year, until.Month, until.Day) : null, recurrence.Count));
    }

    /// <param name="userAddresses">The organiser is no attendee of the own meeting.</param>
    public static IReadOnlyList<Model.AttendeeDraft> ToAttendees(IReadOnlyList<AttendeeDraft> attendees, IReadOnlyList<string> userAddresses, string pointer) =>
        [.. attendees.Select((attendee, index) =>
        {
            var address = attendee.Address.Trim();
            var at = address.LastIndexOf('@');
            var isAddress = at > 0 && at < address.Length - 1 && !address.Any(sign => char.IsWhiteSpace(sign) || char.IsControl(sign) || sign is '<' or '>' or '"' or ',' or ';');
            return !isAddress ? throw GroupwareRefusedException.Invalid($"{pointer}/{index}/address", "This is no mail address.")
                : userAddresses.Contains(address, StringComparer.OrdinalIgnoreCase) ? throw GroupwareRefusedException.Invalid($"{pointer}/{index}/address", "The organiser cannot be invited.")
                : new Model.AttendeeDraft(address, attendee.Name, ToValue<Model.AttendeeRole>(attendee.Role), ToValue<Model.AttendeeKind>(attendee.Kind));
        })];

    public static int ToPriority(string importance) => importance switch { "high" => 1, "low" => 9, _ => 0 };

    /// <summary>A change of text: null leaves it, an empty text clears it.</summary>
    /// <summary>Only the web. Whoever clicks an address of an event must not start anything on their computer.</summary>
    public static string? ToWebAddress(string? text, string pointer) => text is null ? null
        : Uri.TryCreate(text.Trim(), UriKind.Absolute, out var address) && (address.Scheme == Uri.UriSchemeHttps || address.Scheme == Uri.UriSchemeHttp) ? address.AbsoluteUri
        : throw GroupwareRefusedException.Invalid(pointer, "This is no address of the web.");

    public static IReadOnlyList<Model.LinkDraft> ToLinks(IReadOnlyList<EventLink> links, string pointer) =>
        [.. links.Select((link, index) => new Model.LinkDraft(ToWebAddress(link.Address, $"{pointer}/{index}/address")!, string.IsNullOrWhiteSpace(link.Name) ? null : link.Name.Trim())).DistinctBy(link => link.Address)];

    public static Model.Change<string?>? ToChange(string? text) => ChangeIf(text is not null, string.IsNullOrEmpty(text) ? null : text);

    /// <summary>
    /// A change to the value, or none at all. Written as a condition with null for "none", the compiler would take that null for the
    /// value and clear the field.
    /// </summary>
    public static Model.Change<T>? ChangeIf<T>(bool isChanged, T value)
    {
        if (isChanged)
        {
            return new Model.Change<T>(value);
        }

        return default;
    }

    public static GroupwareRefusedException From(Model.CalendarEditException exception, string pointer) => exception.Problem switch
    {
        Model.CalendarEditProblem.OccurrenceNotFound => new(ProblemCodes.NotFound),
        Model.CalendarEditProblem.ExceptionsAffected => new(ProblemCodes.ExceptionsAffected) { Count = exception.AffectedCount },
        Model.CalendarEditProblem.ShiftNotPossible => new(ProblemCodes.ExceptionsAffected, "The occurrences cannot be moved along.") { Count = exception.AffectedCount },
        Model.CalendarEditProblem.RecurrenceUnsupported => new(ProblemCodes.RecurrenceUnsupported),
        Model.CalendarEditProblem.StartOutsidePattern => GroupwareRefusedException.Invalid($"{pointer}/recurrence", "The start is no occurrence of the pattern."),
        Model.CalendarEditProblem.InvalidTimes => GroupwareRefusedException.Invalid($"{pointer}/start", "The times do not fit each other."),
        Model.CalendarEditProblem.AttendeeNotFound => new(ProblemCodes.PermissionDenied, "The person is not invited."),
        _ => new(ProblemCodes.ProviderRefused, "The stored entry is damaged.")
    };

    public static DateTimeOffset ToLocalRange(Instant instant, DateTimeZone zone) =>
        new(instant.InZone(zone).LocalDateTime.ToDateTimeUnspecified(), TimeSpan.Zero);
}
