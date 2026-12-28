namespace Cowlook.Core.Calendar;

/// <param name="Start">The start of the series. It is always its first occurrence.</param>
/// <param name="RuleTexts">Values of RRULE. Only the first one is expanded.</param>
/// <param name="ExtraDates">Values of RDATE.</param>
public sealed record RecurrenceInput(EventTime Start, IReadOnlyList<string> RuleTexts, IReadOnlyList<EventTime> ExtraDates);
