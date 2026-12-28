namespace Cowlook.Persistence.Entities;

/// <summary>core.reminder_state: a reminder that was dismissed or snoozed (architecture/09, 11.2).</summary>
internal sealed class ReminderStateEntity
{
    public required Guid AccountId { get; init; }
    public required Guid CalendarId { get; init; }
    public required string Uid { get; init; }
    public required string OccurrenceKey { get; init; }
    public required string AlarmKey { get; init; }

    /// <summary>Null means dismissed.</summary>
    public DateTimeOffset? SnoozedUntil { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public AccountEntity? Account { get; init; }
}
