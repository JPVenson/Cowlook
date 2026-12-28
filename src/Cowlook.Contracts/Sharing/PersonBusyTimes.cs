namespace Cowlook.Contracts;

/// <param name="IsKnown">False for people of other mail servers, whose calendars nobody here can see.</param>
/// <param name="Periods">In order. Two events at the same time are two periods. Titles and calendars are never part of it.</param>
public sealed record PersonBusyTimes(string Address, bool IsKnown, IReadOnlyList<BusyPeriod> Periods);
