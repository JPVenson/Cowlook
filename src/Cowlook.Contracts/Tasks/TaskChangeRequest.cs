using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <summary>Changes a task, or the whole series if it repeats. A missing member stays as it is; an empty text or list clears the field.</summary>
/// <param name="Status">To complete a task use its own call, which knows how to deal with one that repeats.</param>
/// <param name="Reminders">The whole list.</param>
/// <param name="Steps">The whole list.</param>
/// <param name="Clear">Fields to be emptied: <c>start</c>, <c>due</c>, <c>recurrence</c>, <c>myDay</c> and <c>sortOrder</c>.</param>
/// <param name="Exceptions">As in <see cref="EventChangeRequest.Exceptions"/>. Completed occurrences count as changed ones.</param>
public sealed record TaskChangeRequest(
    [DisplayText(255)] string? Title = null,
    [StringLength(16_000)] string? Notes = null,
    [ItemCount(100)] IReadOnlyList<TaskStep>? Steps = null,
    EventTime? Start = null,
    EventTime? Due = null,
    [AllowedValues("notStarted", "inProgress", "cancelled", null)] string? Status = null,
    [AllowedValues("low", "normal", "high", null)] string? Importance = null,
    [ItemCount(20)] IReadOnlyList<ReminderDraft>? Reminders = null,
    Recurrence? Recurrence = null,
    [ItemCount(50)] IReadOnlyList<string>? Categories = null,
    DateOnly? MyDay = null,
    double? SortOrder = null,
    [ItemCount(5)] IReadOnlyList<string>? Clear = null,
    [AllowedValues("fail", "shift", "drop")] string Exceptions = "drop");
