namespace Cowlook.Contracts;

/// <param name="Items">In display order.</param>
/// <param name="Sources">Where those calendars come from that are not at the account's own server.</param>
public sealed record CalendarListResponse(IReadOnlyList<CalendarSummary> Items, IReadOnlyList<CalendarAccountStatus> Accounts, IReadOnlyList<CalendarSourceSummary> Sources);
