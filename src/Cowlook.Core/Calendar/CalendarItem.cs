using NodaTime;

namespace Cowlook.Core.Calendar;

/// <summary>What events and tasks have in common: one component of a stored resource.</summary>
public abstract record CalendarItem
{
    /// <summary>Shared by the series and all its exceptions, and by the copies of every attendee.</summary>
    public required string Uid { get; init; }

    /// <summary>The original start of the occurrence that this exception replaces. Null for a single item or a series.</summary>
    public EventTime? RecurrenceId { get; init; }

    /// <summary>The key that belongs to <see cref="RecurrenceId"/>, in the value type of the series.</summary>
    public string? OccurrenceKey { get; init; }

    public string Title { get; init; } = "";

    public string? Description { get; init; }

    public Classification Classification { get; init; }

    public IReadOnlyList<string> Categories { get; init; } = [];

    public IReadOnlyList<Reminder> Reminders { get; init; } = [];

    /// <summary>Only for a series.</summary>
    public RecurrenceSpec? Recurrence { get; init; }

    public Participant? Organizer { get; init; }

    public IReadOnlyList<Attendee> Attendees { get; init; } = [];

    public int Sequence { get; init; }

    public Instant? StampedAt { get; init; }

    public Instant? CreatedAt { get; init; }

    public Instant? LastModifiedAt { get; init; }

    /// <summary>The start that recurs and that windows are compared with.</summary>
    public abstract EventTime? AnchorStart { get; }

    /// <summary>The exclusive end that belongs to <see cref="AnchorStart"/>.</summary>
    public abstract EventTime? AnchorEnd { get; }

    /// <summary>Set if the length was given as a duration. Its days follow the wall clock of the zone.</summary>
    public Period? NominalDuration { get; init; }
}
