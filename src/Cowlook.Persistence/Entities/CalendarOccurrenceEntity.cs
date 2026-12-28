using Cowlook.Core.Calendar;

namespace Cowlook.Persistence.Entities;

/// <summary>cache.calendar_occurrence: when an event takes place, for the period around today.</summary>
internal sealed class CalendarOccurrenceEntity
{
    public required Guid AccountId { get; init; }
    public required Guid ObjectId { get; init; }

    /// <summary>Empty for a single event.</summary>
    public required string OccurrenceKey { get; init; }
    public required string ItemKey { get; init; }
    public required Guid CalendarId { get; init; }
    public required TimeKind Kind { get; init; }

    /// <summary>The two instants below are wall-clock time read as UTC.</summary>
    public required bool IsLocal { get; init; }
    public required DateTimeOffset StartsAt { get; init; }
    public required DateTimeOffset EndsAt { get; init; }
    public required string StartLocal { get; init; }
    public required string EndLocal { get; init; }
    public string? StartZone { get; init; }
    public string? EndZone { get; init; }
    public string? SourceZone { get; init; }
    public bool HasReminder { get; init; }
    public AccountEntity? Account { get; init; }
    public CalendarItemEntity? Item { get; init; }
}
