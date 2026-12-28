using NodaTime;

namespace Cowlook.Core.Calendar;

/// <summary>A task. All its times are optional.</summary>
public sealed record CalendarTask : CalendarItem
{
    public EventTime? Start { get; init; }

    public EventTime? Due { get; init; }

    public TaskProgress Status { get; init; }

    public Instant? CompletedAt { get; init; }

    /// <summary>0 to 100.</summary>
    public int? PercentComplete { get; init; }

    /// <summary>1 is the highest and 9 the lowest priority, 0 is none.</summary>
    public int Priority { get; init; }

    public bool IsCompleted => Status == TaskProgress.Completed;

    /// <summary>A series without a start recurs by its due time, as several programs write it.</summary>
    public override EventTime? AnchorStart => Start ?? Due;

    public override EventTime? AnchorEnd => Due ?? Start;
}
