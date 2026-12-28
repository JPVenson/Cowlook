namespace Cowlook.Core.Calendar;

/// <param name="Items">Ordered by start and end.</param>
public sealed record OccurrenceSet(IReadOnlyList<Occurrence> Items, ExpansionStatus Status);
