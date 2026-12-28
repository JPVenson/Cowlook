namespace Cowlook.Contracts;

/// <summary>One task as a list shows it.</summary>
/// <param name="OccurrenceKey">
/// For a task that repeats: the occurrence that comes next, or the one that was completed. Send it back with "complete" and
/// "reopen".
/// </param>
/// <param name="Status"><c>notStarted</c>, <c>inProgress</c>, <c>completed</c> or <c>cancelled</c>.</param>
/// <param name="Importance"><c>low</c>, <c>normal</c> or <c>high</c>.</param>
/// <param name="Due">A <c>date</c> is the day itself.</param>
/// <param name="MyDay">The day the person has put the task into My Day. It counts only on that day.</param>
/// <param name="SortOrder">Set by hand. Null for a task nobody has moved. To move one, give it a value between those of its new neighbours.</param>
/// <param name="AssignedBy">Who has asked the person to do it.</param>
/// <param name="Etag">Send it as <c>If-Match</c> with a change.</param>
public sealed record TaskSummary(
    Guid TaskId,
    string? OccurrenceKey,
    Guid CalendarId,
    Guid AccountId,
    string Title,
    string Status,
    bool IsCompleted,
    DateTimeOffset? CompletedAt,
    string Importance,
    EventTime? Start,
    EventTime? Due,
    bool IsRecurring,
    bool HasReminder,
    bool HasNotes,
    int StepCount,
    int CompletedStepCount,
    DateOnly? MyDay,
    double? SortOrder,
    IReadOnlyList<string> Categories,
    Person? AssignedBy,
    DateTimeOffset? CreatedAt,
    bool CanEdit,
    string Etag);
