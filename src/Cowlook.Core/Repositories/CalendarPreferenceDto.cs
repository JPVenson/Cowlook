namespace Cowlook.Core.Repositories;

/// <summary>What a person has chosen for a calendar. It exists only here.</summary>
/// <param name="NameOverride">For a calendar whose name belongs to somebody else.</param>
public sealed record CalendarPreferenceDto(
    string Color, string? NameOverride, bool IsVisible, double SortOrder, bool RemindersEnabled, bool IsDefault, bool IsDefaultTaskList);
