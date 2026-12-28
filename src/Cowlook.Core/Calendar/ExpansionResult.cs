namespace Cowlook.Core.Calendar;

/// <param name="Starts">Distinct, in order, and in the value type of the series.</param>
public sealed record ExpansionResult(IReadOnlyList<EventTime> Starts, ExpansionStatus Status);
