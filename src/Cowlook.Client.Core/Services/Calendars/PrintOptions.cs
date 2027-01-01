namespace Cowlook.Client.Core.Services.Calendars;

/// <summary>What somebody has chosen for the calendar on paper (specs/ui-05, section 4.5).</summary>
/// <param name="FirstHour">0 to 23. Only for views with hours, like the next one.</param>
/// <param name="LastHour">Exclusive, 1 to 24.</param>
public sealed record PrintOptions(CalendarView View, int FirstHour = 8, int LastHour = 17, bool IsLandscape = false, bool ShowsPlaces = true, bool IsColoured = false)
{
    /// <summary>Whether a view stands on hours.</summary>
    public static bool HasHours(CalendarView view) => view is CalendarView.Day or CalendarView.WorkWeek or CalendarView.Week;
}
