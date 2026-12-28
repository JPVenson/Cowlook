namespace Cowlook.Persistence.Entities;

/// <summary>core.attendee_reply: when an attendee wrote the answer that is in the calendar. The calendar itself has no place for it.</summary>
internal sealed class AttendeeReplyEntity
{
    public required Guid AccountId { get; init; }
    public required string Uid { get; init; }

    /// <summary>Empty for the event or the whole series.</summary>
    public required string OccurrenceKey { get; init; }

    /// <summary>The address in lower case.</summary>
    public required string Attendee { get; init; }
    public DateTimeOffset WrittenAt { get; set; }
    public AccountEntity? Account { get; init; }
}
