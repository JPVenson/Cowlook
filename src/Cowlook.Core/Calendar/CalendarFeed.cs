namespace Cowlook.Core.Calendar;

/// <summary>A calendar from the web, split into its entries.</summary>
/// <param name="Name">What the calendar calls itself, or null.</param>
/// <param name="Color">In the form <c>#RRGGBB</c>, or null.</param>
public sealed record CalendarFeed(string? Name, string? Color, IReadOnlyList<CalendarFeedItem> Items);
