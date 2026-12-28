namespace Cowlook.Contracts;

/// <summary>Changes a calendar. A member that is missing stays as it is.</summary>
/// <param name="Name">Stored at the server for an own calendar, otherwise only in cowlook.</param>
/// <param name="Color">Stored at the server where that is possible, so that other programs show it too.</param>
/// <param name="IsDefault">Only <c>true</c>. The calendar that had it before loses it.</param>
/// <param name="IsDefaultTaskList">Only <c>true</c>.</param>
public sealed record CalendarChangeRequest(
    [DisplayText(100)] string? Name = null,
    [ColorText] string? Color = null,
    bool? IsVisible = null,
    double? SortOrder = null,
    bool? RemindersEnabled = null,
    bool? IsDefault = null,
    bool? IsDefaultTaskList = null);
