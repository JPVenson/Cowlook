namespace Cowlook.Contracts;

/// <summary>With whom somebody shares one of their calendars. Everybody is always in it, because servers have a default for them.</summary>
public sealed record CalendarShareList(IReadOnlyList<CalendarShare> Items);
