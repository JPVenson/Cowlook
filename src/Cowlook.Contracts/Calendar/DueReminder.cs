namespace Cowlook.Contracts;

/// <summary>A reminder that is due or will be soon.</summary>
/// <param name="Id">Opaque. It stays the same for this reminder of this occurrence.</param>
/// <param name="Kind"><c>event</c> or <c>task</c>.</param>
/// <param name="ItemId">The event or the task.</param>
/// <param name="Start">Start of the event, or the due time of the task. Null for a task without one.</param>
/// <param name="DisplayStart">The same in the display zone, <c>yyyy-MM-ddTHH:mm:ss</c>.</param>
/// <param name="DueAt">When to show it. After a snooze that is the new time.</param>
/// <param name="State"><c>pending</c>: later than now. <c>due</c>. <c>snoozed</c>: put off and later than now.</param>
public sealed record DueReminder(
    string Id,
    string Kind,
    Guid ItemId,
    string? OccurrenceKey,
    Guid CalendarId,
    Guid AccountId,
    string Title,
    string? Location,
    EventTime? Start,
    string? DisplayStart,
    bool IsAllDay,
    string? JoinUrl,
    DateTimeOffset DueAt,
    string State);
