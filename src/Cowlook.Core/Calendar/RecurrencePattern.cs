using NodaTime;

namespace Cowlook.Core.Calendar;

/// <summary>One of the six patterns of the editor (architecture/09, 8.6).</summary>
public sealed record RecurrencePattern(RecurrencePatternType Type, int Interval)
{
    public const int MaxInterval = 999;

    /// <summary>For <see cref="RecurrencePatternType.Weekly"/> all days, for the "on weekday" patterns exactly one.</summary>
    public IReadOnlyList<IsoDayOfWeek> DaysOfWeek { get; init; } = [];

    /// <summary>Only for <see cref="RecurrencePatternType.Weekly"/>. It matters when the interval is greater than one.</summary>
    public IsoDayOfWeek FirstDayOfWeek { get; init; } = IsoDayOfWeek.Monday;

    /// <summary>1 to 31. A month without that day is skipped.</summary>
    public int? DayOfMonth { get; init; }

    public int? Month { get; init; }

    public WeekPosition? Position { get; init; }
}
