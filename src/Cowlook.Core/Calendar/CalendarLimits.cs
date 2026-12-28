namespace Cowlook.Core.Calendar;

/// <param name="MaxReminders">For one item.</param>
/// <param name="MaxResourceBytes">Null if the server names no limit.</param>
public sealed record CalendarLimits(int MaxReminders, int? MaxResourceBytes, int? MaxAttendees);
