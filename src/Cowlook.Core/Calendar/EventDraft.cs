namespace Cowlook.Core.Calendar;

/// <summary>A new event. A missing member means "none".</summary>
public sealed record EventDraft
{
    public required string Uid { get; init; }

    public required EventTime Start { get; init; }

    public required EventTime End { get; init; }

    public string Title { get; init; } = "";

    public string? Location { get; init; }

    public string? Description { get; init; }

    public ShowAs ShowAs { get; init; } = ShowAs.Busy;

    public Classification Classification { get; init; }

    public IReadOnlyList<string> Categories { get; init; } = [];

    public string? JoinUrl { get; init; }

    public IReadOnlyList<LinkDraft> Links { get; init; } = [];

    public IReadOnlyList<ReminderDraft> Reminders { get; init; } = [];

    public RecurrenceDraft? Recurrence { get; init; }

    /// <summary>Written only if there are attendees.</summary>
    public Participant? Organizer { get; init; }

    public IReadOnlyList<AttendeeDraft> Attendees { get; init; } = [];
}
