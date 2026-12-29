namespace Cowlook.Contracts;

/// <param name="View"><c>day</c>, <c>workWeek</c>, <c>week</c>, <c>month</c> or <c>agenda</c>.</param>
/// <param name="WebCalendarNoticeSeen">Somebody has read that calendars from the web that were added in SOGo are refreshed only there.</param>
/// <param name="DayCount">How many days the view <c>day</c> shows, 1 to 7.</param>
/// <param name="IsSplit">Whether each calendar has hours of its own, side by side.</param>
public sealed record CalendarViewState(string? View = null, int? DayCount = null, bool? WebCalendarNoticeSeen = null, bool? IsSplit = null);
