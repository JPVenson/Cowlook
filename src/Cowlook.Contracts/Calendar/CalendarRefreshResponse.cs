namespace Cowlook.Contracts;

/// <param name="IsComplete">False if the server needs longer than somebody wants to wait. It goes on, and the stream reports the changes.</param>
public sealed record CalendarRefreshResponse(bool IsComplete, IReadOnlyList<CalendarAccountStatus> Accounts);
