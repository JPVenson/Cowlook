namespace Cowlook.Persistence.Entities;

/// <summary>core.task_preference: what cowlook knows about a task and no calendar server can store (D-62).</summary>
internal sealed class TaskPreferenceEntity
{
    public required Guid AccountId { get; init; }
    public required Guid CalendarId { get; init; }
    public required string Uid { get; init; }
    public DateOnly? MyDay { get; set; }
    public double? SortOrder { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public AccountEntity? Account { get; init; }
}
