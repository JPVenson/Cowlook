namespace Cowlook.Client.Components.Calendars;

/// <summary>An empty time somebody has chosen on the surface.</summary>
/// <param name="Start">In the display zone.</param>
/// <param name="End">Exclusive.</param>
public sealed record SlotRange(DateTime Start, DateTime End, bool IsAllDay);
