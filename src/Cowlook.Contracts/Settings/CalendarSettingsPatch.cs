namespace Cowlook.Contracts;

public sealed record CalendarSettingsPatch(
    string? FirstDayOfWeek = null,
    IReadOnlyList<string>? WorkDays = null,
    WorkingHours? WorkingHours = null,
    int? TimeScaleMinutes = null,
    int? DefaultReminderMinutes = null,
    bool? ShowDeclined = null,
    bool? ShowWeekNumbers = null,
    string? MeetingUrl = null,
    IReadOnlyList<DayHours>? HoursByDay = null,
    string? SecondTimeZone = null,
    int? DefaultDurationMinutes = null,
    string? Shorten = null,
    int? ShortenShort = null,
    int? ShortenLong = null, bool? DeletesInvitations = null);
