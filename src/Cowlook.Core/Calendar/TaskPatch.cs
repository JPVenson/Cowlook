namespace Cowlook.Core.Calendar;

/// <summary>The fields of a task that change. A member that is null leaves its field alone.</summary>
public sealed record TaskPatch
{
    public Change<string?>? Title { get; init; }

    public Change<string?>? Description { get; init; }

    public Change<EventTime?>? Start { get; init; }

    public Change<EventTime?>? Due { get; init; }

    /// <summary>
    /// Completing also writes the time of completion and 100 percent. Any other status removes the time of completion.
    /// </summary>
    public TaskProgress? Status { get; init; }

    public Change<int?>? PercentComplete { get; init; }

    public int? Priority { get; init; }

    public Classification? Classification { get; init; }

    public IReadOnlyList<string>? Categories { get; init; }

    /// <summary>The whole list. An entry with the key of an existing reminder keeps that reminder untouched.</summary>
    public IReadOnlyList<ReminderDraft>? Reminders { get; init; }

    /// <summary>A cleared recurrence turns the series into its first task. Not allowed for a single occurrence.</summary>
    public Change<RecurrenceDraft?>? Recurrence { get; init; }
}
