namespace Cowlook.Client.Components.Calendars;

/// <summary>An empty time somebody has chosen on the surface.</summary>
/// <param name="Start">In the display zone.</param>
/// <param name="End">Exclusive.</param>
/// <param name="CalendarId">The calendar in whose hours it was chosen, or null if all of them share the same ones.</param>
public sealed record SlotRange(DateTime Start, DateTime End, bool IsAllDay, Guid? CalendarId = null);
