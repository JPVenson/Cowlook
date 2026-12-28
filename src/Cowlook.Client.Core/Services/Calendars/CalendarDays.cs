using System.Globalization;

namespace Cowlook.Client.Core.Services.Calendars;

/// <summary>Which days a view shows, and where "back" and "forward" lead (specs/ui-05, section 4.1).</summary>
public static class CalendarDays
{
    /// <summary>How far the agenda looks at first, and how much each further step adds.</summary>
    public const int AgendaDays = 28;

    /// <param name="capacity">How many columns there is room for. A view that needs more shows as many days, beginning at the anchor.</param>
    public static IReadOnlyList<DateOnly> Of(
        CalendarView view, DateOnly anchor, DayOfWeek firstDay, IReadOnlyList<DayOfWeek> workDays, int dayCount, int capacity = 7)
    {
        DateOnly[] days = view switch
        {
            CalendarView.Day => Run(anchor, Math.Clamp(dayCount, 1, 7)),
            CalendarView.WorkWeek => WorkWeek(anchor, firstDay, workDays),
            CalendarView.Week => Run(StartOfWeek(anchor, firstDay), 7),
            CalendarView.Month => Month(anchor, firstDay),
            _ => Run(anchor, AgendaDays)
        };
        return view is CalendarView.Month or CalendarView.Agenda || days.Length <= capacity ? days : Run(anchor, Math.Max(1, capacity));
    }

    /// <summary>The anchor of the next or the previous period.</summary>
    /// <param name="shown">How many days are on the screen, which can be fewer than the view asks for.</param>
    public static DateOnly Step(CalendarView view, DateOnly anchor, int direction, int shown) => view switch
    {
        CalendarView.Day => anchor.AddDays(direction * shown),
        CalendarView.Month => anchor.AddMonths(direction),
        CalendarView.Week when shown < 7 => anchor.AddDays(direction * shown),
        _ => anchor.AddDays(direction * 7)
    };

    public static DateOnly StartOfWeek(DateOnly date, DayOfWeek firstDay) => date.AddDays(-(((int)date.DayOfWeek - (int)firstDay + 7) % 7));

    /// <summary>The days of the week in the order of the calendar.</summary>
    public static IReadOnlyList<DayOfWeek> Week(DayOfWeek firstDay) => [.. Enumerable.Range(0, 7).Select(offset => (DayOfWeek)(((int)firstDay + offset) % 7))];

    /// <summary>ISO 8601 where weeks begin on Monday, otherwise the week of 1 January is the first.</summary>
    public static int WeekNumber(DateOnly date, DayOfWeek firstDay)
    {
        var day = date.ToDateTime(TimeOnly.MinValue);
        return firstDay == DayOfWeek.Monday
            ? ISOWeek.GetWeekOfYear(day)
            : CultureInfo.InvariantCulture.Calendar.GetWeekOfYear(StartOfWeek(date, firstDay).AddDays(6).ToDateTime(TimeOnly.MinValue), CalendarWeekRule.FirstDay, firstDay);
    }

    private static DateOnly[] Run(DateOnly start, int count) => [.. Enumerable.Range(0, count).Select(start.AddDays)];

    private static DateOnly[] WorkWeek(DateOnly anchor, DayOfWeek firstDay, IReadOnlyList<DayOfWeek> workDays)
    {
        DateOnly[] days = [.. Run(StartOfWeek(anchor, firstDay), 7).Where(day => workDays.Contains(day.DayOfWeek))];
        return days.Length == 0 ? Run(anchor, 1) : days;
    }

    private static DateOnly[] Month(DateOnly anchor, DayOfWeek firstDay)
    {
        var first = new DateOnly(anchor.Year, anchor.Month, 1);
        var start = StartOfWeek(first, firstDay);
        var end = StartOfWeek(first.AddMonths(1).AddDays(-1), firstDay).AddDays(7);
        return Run(start, end.DayNumber - start.DayNumber);
    }
}
