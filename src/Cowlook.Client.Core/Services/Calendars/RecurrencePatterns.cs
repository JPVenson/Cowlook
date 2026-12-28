using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services.Calendars;

/// <summary>What the editor for repetitions offers for a start date (specs/ui-05, section 8.4).</summary>
public static class RecurrencePatterns
{
    private static readonly string[] Positions = ["first", "second", "third", "fourth"];

    /// <summary>The pattern of this type that has the date as its first occurrence. The server demands that.</summary>
    /// <param name="position">For a pattern on a weekday: which of the possible positions, or null for the usual one.</param>
    /// <param name="days">For a weekly pattern: more days than that of the date.</param>
    public static RecurrencePattern For(
        string type, DateOnly start, int interval, DayOfWeek firstDay, IReadOnlyList<string>? days = null, string? position = null)
    {
        var day = CalendarPreferences.NameOf(start.DayOfWeek);
        var chosen = position is not null && PositionsOf(start).Contains(position) ? position : PositionsOf(start)[0];
        return type switch
        {
            "weekly" => new(type, interval, [.. CalendarDays.Week(DayOfWeek.Monday).Select(CalendarPreferences.NameOf).Where(name => name == day || days?.Contains(name) == true)],
                firstDay is DayOfWeek.Sunday or DayOfWeek.Saturday ? CalendarPreferences.NameOf(firstDay) : "monday"),
            "monthlyOnDay" => new(type, interval, DayOfMonth: start.Day),
            "monthlyOnWeekday" => new(type, interval, [day], Position: chosen),
            "yearlyOnDate" => new(type, interval, DayOfMonth: start.Day, Month: start.Month),
            "yearlyOnWeekday" => new(type, interval, [day], Month: start.Month, Position: chosen),
            _ => new("daily", interval)
        };
    }

    /// <summary>A fourth weekday can be the last one as well, and a fifth one is always the last.</summary>
    public static IReadOnlyList<string> PositionsOf(DateOnly date)
    {
        var index = (date.Day - 1) / 7;
        var isLast = date.AddDays(7).Month != date.Month;
        return index > 3 ? ["last"] : isLast ? [Positions[index], "last"] : [Positions[index]];
    }

    /// <summary>
    /// The same pattern for another start. What the person has chosen stays, what followed from the old date follows the new one.
    /// </summary>
    public static RecurrencePattern Follow(RecurrencePattern pattern, DateOnly before, DateOnly after, DayOfWeek firstDay)
    {
        var old = CalendarPreferences.NameOf(before.DayOfWeek);
        return For(pattern.Type, after, pattern.Interval, firstDay, [.. pattern.DaysOfWeek?.Where(day => day != old) ?? []], pattern.Position);
    }
}
