namespace Cowlook.Contracts;

/// <param name="Notes">Without the steps.</param>
public sealed record TaskDetail(
    TaskSummary Summary, string? Notes, IReadOnlyList<TaskStep> Steps, IReadOnlyList<ReminderSummary> Reminders, Recurrence? Recurrence, int? PercentComplete);
