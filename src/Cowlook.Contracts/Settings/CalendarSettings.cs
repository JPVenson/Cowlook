namespace Cowlook.Contracts;

/// <summary>How somebody sees calendars (specs/ui-04, section 5.5).</summary>
/// <param name="FirstDayOfWeek"><c>auto</c> for what is usual in the language, or <c>monday</c> to <c>sunday</c>.</param>
/// <param name="WorkDays"><c>monday</c> to <c>sunday</c>, at least one.</param>
/// <param name="TimeScaleMinutes">60, 30 or 15: how far the lines of a day are apart.</param>
/// <param name="DefaultReminderMinutes">Of a new event with a time. -1 for none.</param>
/// <param name="MeetingUrl">Where this person meets others online, or an empty text for what the operator offers. <c>{id}</c> in it stands for a new name each time.</param>
public sealed record CalendarSettings(
    string FirstDayOfWeek,
    IReadOnlyList<string> WorkDays,
    WorkingHours WorkingHours,
    int TimeScaleMinutes,
    int DefaultReminderMinutes,
    bool ShowDeclined,
    bool ShowWeekNumbers,
    string MeetingUrl = "");
