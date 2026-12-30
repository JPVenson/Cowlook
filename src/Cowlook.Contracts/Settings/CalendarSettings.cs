namespace Cowlook.Contracts;

/// <summary>How somebody sees calendars (specs/ui-04, section 5.5).</summary>
/// <param name="FirstDayOfWeek"><c>auto</c> for what is usual in the language, or <c>monday</c> to <c>sunday</c>.</param>
/// <param name="WorkDays"><c>monday</c> to <c>sunday</c>, at least one.</param>
/// <param name="TimeScaleMinutes">60, 30, 15, 10, 6 or 5: how far the lines of a day are apart.</param>
/// <param name="DefaultReminderMinutes">Of a new event with a time. -1 for none.</param>
/// <param name="MeetingUrl">Where this person meets others online, or an empty text for what the operator offers. <c>{id}</c> in it stands for a new name each time.</param>
/// <param name="DefaultDurationMinutes">How long a new event is if nobody says so: 15, 30, 45, 60, 90 or 120.</param>
/// <param name="Shorten">Leaves a break between events: <c>endEarly</c>, <c>startLate</c> or <c>none</c>. Only for new ones.</param>
/// <param name="ShortenShort">Minutes that an event of less than an hour gives up.</param>
/// <param name="ShortenLong">Minutes that a longer one gives up.</param>
/// <param name="DeletesInvitations">An invitation in the mail goes to the trash once it is answered.</param>
/// <param name="HoursByDay">Days whose working hours differ from <paramref name="WorkingHours"/>.</param>
/// <param name="SecondTimeZone">The id of a time zone whose hours stand beside the others, or an empty text.</param>
public sealed record CalendarSettings(
    string FirstDayOfWeek,
    IReadOnlyList<string> WorkDays,
    WorkingHours WorkingHours,
    int TimeScaleMinutes,
    int DefaultReminderMinutes,
    bool ShowDeclined,
    bool ShowWeekNumbers,
    string MeetingUrl = "",
    IReadOnlyList<DayHours>? HoursByDay = null,
    string SecondTimeZone = "",
    int DefaultDurationMinutes = 30,
    string Shorten = "none",
    int ShortenShort = 5,
    int ShortenLong = 10,
    bool DeletesInvitations = false);
