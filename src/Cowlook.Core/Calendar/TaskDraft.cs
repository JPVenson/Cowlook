namespace Cowlook.Core.Calendar;

/// <summary>A new task. A missing member means "none".</summary>
public sealed record TaskDraft
{
    public required string Uid { get; init; }

    public string Title { get; init; } = "";

    public string? Description { get; init; }

    public EventTime? Start { get; init; }

    public EventTime? Due { get; init; }

    public TaskProgress Status { get; init; }

    /// <summary>0 to 100.</summary>
    public int? PercentComplete { get; init; }

    /// <summary>1 is the highest and 9 the lowest priority, 0 is none.</summary>
    public int Priority { get; init; }

    public Classification Classification { get; init; }

    public IReadOnlyList<string> Categories { get; init; } = [];

    public IReadOnlyList<ReminderDraft> Reminders { get; init; } = [];

    /// <summary>Needs a start or a due time.</summary>
    public RecurrenceDraft? Recurrence { get; init; }
}
