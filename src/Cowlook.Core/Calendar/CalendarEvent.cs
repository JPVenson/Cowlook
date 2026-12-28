namespace Cowlook.Core.Calendar;

/// <summary>A single event, a series or an exception of a series.</summary>
public sealed record CalendarEvent : CalendarItem
{
    public required EventTime Start { get; init; }

    /// <summary>Exclusive, and of the same kind as the start.</summary>
    public required EventTime End { get; init; }

    public string? Location { get; init; }

    public EventStatus Status { get; init; }

    public ShowAs ShowAs { get; init; } = ShowAs.Busy;

    /// <summary>The first link to an online meeting that is found.</summary>
    public string? JoinUrl { get; init; }

    public IReadOnlyList<AttachmentRef> Attachments { get; init; } = [];

    public override EventTime? AnchorStart => Start;

    public override EventTime? AnchorEnd => End;
}
