namespace Cowlook.Contracts;

/// <param name="Start">Wall-clock time in the zone of the question, for example <c>2026-12-29T10:00:00</c>.</param>
/// <param name="End">Exclusive.</param>
public sealed record BusyPeriod(string Start, string End);
