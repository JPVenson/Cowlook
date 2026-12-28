namespace Cowlook.Core.Repositories;

/// <param name="Key">Empty for a single event.</param>
/// <param name="ItemKey">The item that describes this occurrence.</param>
public sealed record IndexedOccurrenceDto(string Key, string ItemKey, CalendarTimeDto Start, CalendarTimeDto End, bool HasReminder);
