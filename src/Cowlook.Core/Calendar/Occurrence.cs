using NodaTime;

namespace Cowlook.Core.Calendar;

/// <summary>One appearance of an item in the calendar.</summary>
/// <param name="Item">The series or single item, or the exception that replaces this occurrence.</param>
/// <param name="Key">Null for a single item.</param>
/// <param name="End">Exclusive.</param>
public sealed record Occurrence(CalendarItem Item, string? Key, EventTime Start, EventTime End)
{
    public bool IsException => Item.RecurrenceId is not null;

    /// <summary>
    /// Whether the occurrence is visible in a window for somebody in the given zone. Only here a date or a floating time
    /// becomes an instant. An occurrence without a length counts at its start.
    /// </summary>
    public bool Overlaps(Interval window, DateTimeZone displayZone)
    {
        var start = Start.ToInstant(displayZone);
        var end = End.ToInstant(displayZone);
        return start < window.End && (end > window.Start || start >= window.Start);
    }
}
