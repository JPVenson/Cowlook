namespace Cowlook.Contracts;

/// <param name="Items">In display order.</param>
public sealed record CalendarListResponse(IReadOnlyList<CalendarSummary> Items, IReadOnlyList<CalendarAccountStatus> Accounts);
