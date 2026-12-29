namespace Cowlook.Core.Calendar;

/// <summary>The fields of an event that change. A member that is null leaves its field alone.</summary>
public sealed record EventPatch
{
    public Change<string?>? Title { get; init; }

    /// <summary>Start and end change together.</summary>
    public (EventTime Start, EventTime End)? Times { get; init; }

    public Change<string?>? Location { get; init; }

    /// <summary>An HTML description of another program is removed, because it would no longer fit.</summary>
    public Change<string?>? Description { get; init; }

    public ShowAs? ShowAs { get; init; }

    public Classification? Classification { get; init; }

    public EventStatus? Status { get; init; }

    public IReadOnlyList<string>? Categories { get; init; }

    /// <summary>Where people meet online.</summary>
    public Change<string?>? JoinUrl { get; init; }

    /// <summary>The whole list of links. Files that lie inside of the event stay.</summary>
    public IReadOnlyList<LinkDraft>? Links { get; init; }

    /// <summary>The whole list. An entry with the key of an existing reminder keeps that reminder untouched.</summary>
    public IReadOnlyList<ReminderDraft>? Reminders { get; init; }

    /// <summary>A cleared recurrence turns the series into its first event. Not allowed for a single occurrence.</summary>
    public Change<RecurrenceDraft?>? Recurrence { get; init; }

    /// <summary>The whole list. The answers of people who stay are kept. An empty list also removes the organiser.</summary>
    public IReadOnlyList<AttendeeDraft>? Attendees { get; init; }

    /// <summary>Used if the event gets its first attendees.</summary>
    public Participant? Organizer { get; init; }
}
