namespace Cowlook.Contracts;

/// <summary>A list of tasks. Name, colour, order and default are those of the calendar with the same id and are changed there.</summary>
/// <param name="OpenCount">Tasks that are not done.</param>
/// <param name="CanLeave">It belongs to a colleague. Deleting it only takes it out of the list.</param>
public sealed record TaskListSummary(
    Guid CalendarId, Guid AccountId, string Name, string Color, string? Owner, bool IsDefault, bool CanWrite, bool CanManage, int OpenCount,
    bool CanShare = false, bool CanLeave = false);
