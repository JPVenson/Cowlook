namespace Cowlook.Core.Calendar;

/// <summary>The content of one resource: a single item, or a series with its exceptions.</summary>
/// <param name="Method">The scheduling method of a message, in upper case. Stored resources have none.</param>
/// <param name="Items">The series or single item first, then the exceptions. Empty if nothing could be read.</param>
public sealed record ParsedCalendarObject(
    ParseStatus Status, CalendarObjectMarks Marks, string? Uid, string? Method, IReadOnlyList<CalendarItem> Items)
{
    public IEnumerable<CalendarEvent> Events => Items.OfType<CalendarEvent>();

    public IEnumerable<CalendarTask> Tasks => Items.OfType<CalendarTask>();

    /// <summary>The single item or the series. Null if there are only exceptions.</summary>
    public CalendarItem? Main => Items.FirstOrDefault(item => item.RecurrenceId is null);

    public bool IsRecurring => Main?.Recurrence is not null;
}
