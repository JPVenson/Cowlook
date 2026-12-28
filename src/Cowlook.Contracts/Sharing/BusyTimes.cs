namespace Cowlook.Contracts;

/// <param name="People">In the order of the question.</param>
public sealed record BusyTimes(IReadOnlyList<PersonBusyTimes> People);
