namespace Cowlook.Client.Core.Services.Calendars;

/// <summary>The events of days that need not be on the screen.</summary>
/// <param name="HasFailed">Not all of them could be read.</param>
/// <param name="IsTruncated">There are more than the server hands out at once.</param>
public sealed record CalendarRange(IReadOnlyList<CalendarItem> Items, bool HasFailed, bool IsTruncated);
