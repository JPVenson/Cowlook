namespace Cowlook.Contracts;

/// <param name="Name">Of the colleague, as the server knows them.</param>
public sealed record SharedCalendarList(string Owner, string? Name, IReadOnlyList<SharedCalendar> Items);
