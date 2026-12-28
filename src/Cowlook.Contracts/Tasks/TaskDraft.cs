using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <summary>A new task. A missing member means "none".</summary>
/// <param name="Due">With kind <c>date</c> the day itself. Start and due have the same kind.</param>
/// <param name="Reminders">Minutes count back from the due time, or from the start without one. Without either only a fixed time is possible.</param>
/// <param name="Recurrence">Needs a due time or a start.</param>
public sealed record TaskDraft(
    [Required, DisplayText(255)] string Title,
    [StringLength(16_000)] string? Notes = null,
    [ItemCount(100)] IReadOnlyList<TaskStep>? Steps = null,
    EventTime? Start = null,
    EventTime? Due = null,
    [AllowedValues("low", "normal", "high")] string Importance = "normal",
    [ItemCount(20)] IReadOnlyList<ReminderDraft>? Reminders = null,
    Recurrence? Recurrence = null,
    [ItemCount(50)] IReadOnlyList<string>? Categories = null,
    DateOnly? MyDay = null,
    double? SortOrder = null);
