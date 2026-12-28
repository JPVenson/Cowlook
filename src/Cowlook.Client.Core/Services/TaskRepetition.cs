using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <summary>The usual ways a task repeats, and the days a pattern names.</summary>
public static class TaskRepetition
{
    /// <summary>What a menu offers. Everything else needs the editor.</summary>
    public static readonly IReadOnlyList<string> Presets = ["daily", "weekdays", "weekly", "monthly", "yearly"];

    private static readonly string[] Weekdays = ["monday", "tuesday", "wednesday", "thursday", "friday"];
    private static readonly string[] Positions = ["first", "second", "third", "fourth", "last"];

    /// <summary>Four years and a leap day: after that every pattern has had its turn.</summary>
    private const int LongestWait = 8 * 366;

    public static string NameOf(DayOfWeek day) => day.ToString().ToLowerInvariant();

    /// <summary>First to fourth, or last for a fifth one.</summary>
    public static string PositionOf(DateOnly day) => Positions[(day.Day - 1) / 7];

    /// <param name="day">The day it is due for the first time. It decides on which day of the week, month or year.</param>
    public static Recurrence Create(string preset, DateOnly day) => new(preset switch
    {
        "daily" => new("daily"),
        "weekdays" => new("weekly", DaysOfWeek: Weekdays, FirstDayOfWeek: "monday"),
        "weekly" => new("weekly", DaysOfWeek: [NameOf(day.DayOfWeek)], FirstDayOfWeek: "monday"),
        "monthly" => new("monthlyOnDay", DayOfMonth: day.Day),
        "yearly" => new("yearlyOnDate", DayOfMonth: day.Day, Month: day.Month),
        _ => throw new ArgumentOutOfRangeException(nameof(preset), preset, null)
    });

    /// <summary>The entry of the menu that means the same, or null.</summary>
    public static string? PresetOf(Recurrence? recurrence, DateOnly day) => recurrence is { Pattern: { } pattern, Until: null, Count: null }
        ? Presets.FirstOrDefault(preset => AreSame(Create(preset, day).Pattern!, pattern)) : null;

    /// <summary>The first day of a pattern from a day on. A task has to begin on a day of its pattern.</summary>
    public static DateOnly FirstDay(RecurrencePattern pattern, DateOnly from)
    {
        for (var offset = 0; offset < LongestWait; offset++)
        {
            if (IsOn(pattern, from.AddDays(offset)))
            {
                return from.AddDays(offset);
            }
        }

        return from;
    }

    /// <summary>The same pattern for another day. One with several days of the week stays, because nobody can say which of them moves.</summary>
    public static RecurrencePattern MoveTo(RecurrencePattern pattern, DateOnly day) => pattern.Type switch
    {
        _ when IsOn(pattern, day) => pattern,
        "weekly" when pattern.DaysOfWeek is { Count: 1 } => pattern with { DaysOfWeek = [NameOf(day.DayOfWeek)] },
        "monthlyOnDay" => pattern with { DayOfMonth = day.Day },
        "monthlyOnWeekday" => pattern with { DaysOfWeek = [NameOf(day.DayOfWeek)], Position = PositionOf(day) },
        "yearlyOnDate" => pattern with { Month = day.Month, DayOfMonth = day.Day },
        "yearlyOnWeekday" => pattern with { Month = day.Month, DaysOfWeek = [NameOf(day.DayOfWeek)], Position = PositionOf(day) },
        _ => pattern
    };

    public static bool IsOn(RecurrencePattern pattern, DateOnly day) => pattern.Type switch
    {
        "weekly" => IsDay(pattern, day),
        "monthlyOnDay" => day.Day == pattern.DayOfMonth,
        "monthlyOnWeekday" => IsDay(pattern, day) && IsPosition(pattern, day),
        "yearlyOnDate" => day.Month == pattern.Month && day.Day == pattern.DayOfMonth,
        "yearlyOnWeekday" => day.Month == pattern.Month && IsDay(pattern, day) && IsPosition(pattern, day),
        _ => true
    };

    private static bool IsDay(RecurrencePattern pattern, DateOnly day) => pattern.DaysOfWeek?.Contains(NameOf(day.DayOfWeek)) ?? true;

    private static bool IsPosition(RecurrencePattern pattern, DateOnly day) =>
        pattern.Position == "last" ? day.AddDays(7).Month != day.Month : (day.Day - 1) / 7 == Array.IndexOf(Positions, pattern.Position);

    private static bool AreSame(RecurrencePattern one, RecurrencePattern other) =>
        (one.Type, one.Interval, one.DayOfMonth, one.Month, one.Position) == (other.Type, other.Interval, other.DayOfMonth, other.Month, other.Position)
        && (one.DaysOfWeek ?? []).Order(StringComparer.Ordinal).SequenceEqual((other.DaysOfWeek ?? []).Order(StringComparer.Ordinal));
}
