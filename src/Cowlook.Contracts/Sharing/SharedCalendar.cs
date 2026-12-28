namespace Cowlook.Contracts;

/// <summary>A calendar of a colleague that this person may see.</summary>
/// <param name="Key">Identifies it among those of the colleague.</param>
/// <param name="Access"><c>write</c>, <c>read</c> or <c>freeBusy</c>.</param>
/// <param name="IsAdded">It is among the calendars of this person already.</param>
public sealed record SharedCalendar(string Key, string Name, string Access, bool HoldsEvents, bool HoldsTasks, bool IsAdded);
