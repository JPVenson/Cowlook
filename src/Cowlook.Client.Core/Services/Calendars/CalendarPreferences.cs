using System.Globalization;
using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services.Calendars;

/// <summary>The calendar settings in the types the client works with.</summary>
/// <param name="FirstDayOfWeek">Null for what is usual in the language.</param>
/// <param name="SlotMinutes">How far the lines of a day are apart: 60, 30 or 15.</param>
/// <param name="DefaultReminder">Minutes before a new event with a time, or null for none.</param>
/// <param name="DayCount">How many days the day view shows.</param>
/// <param name="IsWebNoticeSeen">Somebody has read the notice about calendars from the web in SOGo.</param>
/// <param name="IsSplit">Each calendar has hours of its own, side by side.</param>
/// <param name="MeetingUrl">Where the person meets others online, or an empty text for what the operator offers.</param>
public sealed record CalendarPreferences(
    DayOfWeek? FirstDayOfWeek, IReadOnlyList<DayOfWeek> WorkDays, TimeOnly WorkStart, TimeOnly WorkEnd, int SlotMinutes, int? DefaultReminder,
    bool ShowDeclined, bool ShowWeekNumbers, CalendarView View, int DayCount, bool IsWebNoticeSeen = false, bool IsSplit = false, string MeetingUrl = "")
{
    /// <summary>Shown until the settings have been read.</summary>
    public static readonly CalendarPreferences Default = new(
        null, [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday],
        new(8, 0), new(17, 0), 30, 15, ShowDeclined: false, ShowWeekNumbers: false, CalendarView.Week, 1);

    /// <summary>How far a dragged event moves at least.</summary>
    public int StepMinutes => Math.Min(SlotMinutes, 30);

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
        settings.MeetingUrl);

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
