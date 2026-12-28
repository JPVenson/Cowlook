namespace Cowlook.Client.Core.Services.Calendars;

/// <summary>Events that are only counted because too many happen at the same time.</summary>
public sealed record HiddenEvents(IReadOnlyList<CalendarItem> Items, int Start, int End, int Column, int ColumnCount);
