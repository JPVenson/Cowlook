using System.Globalization;
using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services.Calendars;

/// <summary>The calendar settings in the types the client works with.</summary>
/// <param name="FirstDayOfWeek">Null for what is usual in the language.</param>
/// <param name="SlotMinutes">How far the lines of a day are apart: 60, 30, 15, 10, 6 or 5.</param>
/// <param name="DefaultReminder">Minutes before a new event with a time, or null for none.</param>
/// <param name="DayCount">How many days the day view shows.</param>
/// <param name="IsWebNoticeSeen">Somebody has read the notice about calendars from the web in SOGo.</param>
/// <param name="IsSplit">Each calendar has hours of its own, side by side.</param>
/// <param name="MeetingUrl">Where the person meets others online, or an empty text for what the operator offers.</param>
public sealed record CalendarPreferences(
    DayOfWeek? FirstDayOfWeek, IReadOnlyList<DayOfWeek> WorkDays, TimeOnly WorkStart, TimeOnly WorkEnd, int SlotMinutes, int? DefaultReminder,
    bool ShowDeclined, bool ShowWeekNumbers, CalendarView View, int DayCount, bool IsWebNoticeSeen = false, bool IsSplit = false, string MeetingUrl = "")
{
    /// <summary>Days whose working hours differ from the usual ones.</summary>
    public IReadOnlyDictionary<DayOfWeek, (TimeOnly Start, TimeOnly End)> HoursByDay { get; init; } = new Dictionary<DayOfWeek, (TimeOnly, TimeOnly)>();

    /// <summary>IANA id of a zone whose hours stand beside the others, or null.</summary>
    public string? SecondZone { get; init; }

    /// <summary>Shown until the settings have been read.</summary>
    public static readonly CalendarPreferences Default = new(
        null, [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday],
        new(8, 0), new(17, 0), 30, 15, ShowDeclined: false, ShowWeekNumbers: false, CalendarView.Week, 1);

    /// <summary>How far a dragged event moves at least.</summary>
    public int StepMinutes => Math.Min(SlotMinutes, 30);

    /// <summary>How long a new event is if nobody says so.</summary>
    public TimeSpan DefaultDuration { get; init; } = TimeSpan.FromMinutes(30);

    /// <summary><c>endEarly</c>, <c>startLate</c> or <c>none</c>.</summary>
    public string Shorten { get; init; } = "none";

    /// <summary>Minutes that an event of less than an hour gives up.</summary>
    public int ShortenShort { get; init; } = 5;

    /// <summary>Minutes that a longer one gives up.</summary>
    public int ShortenLong { get; init; } = 10;

    /// <summary>Leaves a break beside a new event, if somebody wants that. Whole days and what would be over at once stay as they are.</summary>
    public (DateTime Start, DateTime End) LeaveBreak(DateTime start, DateTime end)
    {
        var length = end - start;
        var gap = TimeSpan.FromMinutes(length < TimeSpan.FromHours(1) ? ShortenShort : ShortenLong);
        return Shorten == "none" || length >= TimeSpan.FromDays(1) || length < 2 * gap ? (start, end) : Shorten == "startLate" ? (start + gap, end) : (start, end - gap);
    }

    /// <summary>The times of a new event of which only the beginning is known.</summary>
    public (DateTime Start, DateTime End) TimesFrom(DateTime start) => LeaveBreak(start, start + DefaultDuration);

    /// <summary>When work begins and ends on such a day, whether it is a work day or not.</summary>
    public (TimeOnly Start, TimeOnly End) HoursOn(DayOfWeek day) => HoursByDay.TryGetValue(day, out var hours) ? hours : (WorkStart, WorkEnd);

    public static CalendarPreferences From(CalendarSettings settings, CalendarViewState? state) => new(
        settings.FirstDayOfWeek == "auto" ? null : ParseDay(settings.FirstDayOfWeek),
        [.. settings.WorkDays.Select(ParseDay)],
        ParseTime(settings.WorkingHours.Start, Default.WorkStart),
        ParseTime(settings.WorkingHours.End, Default.WorkEnd),
        settings.TimeScaleMinutes,
        settings.DefaultReminderMinutes < 0 ? null : settings.DefaultReminderMinutes,
        settings.ShowDeclined,
        settings.ShowWeekNumbers,
        Enum.TryParse<CalendarView>(state?.View, ignoreCase: true, out var view) ? view : CalendarView.Week,
        Math.Clamp(state?.DayCount ?? 1, 1, 7),
        state?.WebCalendarNoticeSeen == true,
        state?.IsSplit == true,
        settings.MeetingUrl)
    {
        HoursByDay = (settings.HoursByDay ?? []).ToDictionary(hours => ParseDay(hours.Day), hours => (ParseTime(hours.Start, Default.WorkStart), ParseTime(hours.End, Default.WorkEnd))),
        SecondZone = settings.SecondTimeZone.Length == 0 ? null : settings.SecondTimeZone,
        DefaultDuration = TimeSpan.FromMinutes(settings.DefaultDurationMinutes),
        Shorten = settings.Shorten,
        ShortenShort = settings.ShortenShort,
        ShortenLong = settings.ShortenLong
    };

    public static DayOfWeek ParseDay(string name) => Enum.Parse<DayOfWeek>(name, ignoreCase: true);

    /// <summary>The name of a day as the API writes it.</summary>
    public static string NameOf(DayOfWeek day) => day switch
    {
        DayOfWeek.Monday => "monday",
        DayOfWeek.Tuesday => "tuesday",
        DayOfWeek.Wednesday => "wednesday",
        DayOfWeek.Thursday => "thursday",
        DayOfWeek.Friday => "friday",
        DayOfWeek.Saturday => "saturday",
        _ => "sunday"
    };

    public DayOfWeek FirstDay(CultureInfo culture) => FirstDayOfWeek ?? culture.DateTimeFormat.FirstDayOfWeek;

    private static TimeOnly ParseTime(string? text, TimeOnly fallback) =>
        TimeOnly.TryParseExact(text, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time) ? time : fallback;
}
