namespace Cowlook.Persistence.Entities;

/// <summary>core.calendar_preference: what a person has chosen for a calendar. It exists nowhere else (D-62).</summary>
internal sealed class CalendarPreferenceEntity
{
    public required Guid AccountId { get; init; }
    public required Guid CalendarId { get; init; }
    public required string Color { get; set; }
    public string? NameOverride { get; set; }
    public bool IsVisible { get; set; }
    public double SortOrder { get; set; }
    public bool RemindersEnabled { get; set; }
    public bool IsDefault { get; set; }
    public bool IsDefaultTaskList { get; set; }
    public AccountEntity? Account { get; init; }
}
