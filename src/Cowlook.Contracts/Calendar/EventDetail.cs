namespace Cowlook.Contracts;

/// <summary>One event, one occurrence, or a whole series with everything there is.</summary>
/// <param name="Summary">For a series its first occurrence.</param>
/// <param name="Reminders">Every one, also those of other programs.</param>
/// <param name="Recurrence">Of the series, also in the detail of an occurrence. Null for a single event.</param>
/// <param name="SeriesStart">Start of the series.</param>
/// <param name="ExceptionCount">Occurrences that were changed or deleted. A new start or pattern of the series affects them.</param>
/// <param name="CanEditSeries">False if the rule is too unusual. Then only single occurrences can be changed.</param>
/// <param name="HasUncertainZone">A time zone was unknown, so the time may be wrong. Warn the person.</param>
public sealed record EventDetail(
    EventSummary Summary,
    string? Description,
    IReadOnlyList<AttendeeSummary> Attendees,
    IReadOnlyList<ReminderSummary> Reminders,
    Recurrence? Recurrence,
    EventTime? SeriesStart,
    int ExceptionCount,
    bool CanEditSeries,
    bool HasUncertainZone,
    IReadOnlyList<EventAttachment> Attachments);
