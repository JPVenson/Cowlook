using Cowlook.Core.Calendar;

namespace Cowlook.Persistence.Entities;

/// <summary>cache.calendar: what the server says about a calendar or a task list, and how far it has been read.</summary>
internal sealed class CalendarEntity
{
    public required Guid AccountId { get; init; }
    public required Guid Id { get; init; }
    public required string Name { get; set; }
    public string? Description { get; set; }
    public string? ServerColor { get; set; }
    public string? OwnerAddress { get; set; }
    public CalendarAccess Access { get; set; }
    public CalendarKind Kind { get; set; }
    public CalendarContents Contents { get; set; }
    public CalendarCapabilities Capabilities { get; set; }
    public bool IsServerDefault { get; set; }

    /// <summary>Null until everything was read once.</summary>
    public string? Checkpoint { get; set; }
    public DateTimeOffset? ComparedAt { get; set; }
    public AccountEntity? Account { get; init; }
    public ContainerEntity? Container { get; init; }
    public CalendarPreferenceEntity? Preference { get; init; }
}
