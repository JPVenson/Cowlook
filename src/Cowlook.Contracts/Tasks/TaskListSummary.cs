namespace Cowlook.Contracts;

/// <summary>A list of tasks. Name, colour, order and default are those of the calendar with the same id and are changed there.</summary>
/// <param name="OpenCount">Tasks that are not done.</param>
public sealed record TaskListSummary(
    Guid CalendarId, Guid AccountId, string Name, string Color, string? Owner, bool IsDefault, bool CanWrite, bool CanManage, int OpenCount);
