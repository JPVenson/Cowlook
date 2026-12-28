namespace Cowlook.Core.Calendar;

/// <param name="Pattern">The structured form if the rule is exactly one of the six patterns, otherwise null.</param>
/// <param name="Range">Belongs to <paramref name="Pattern"/>.</param>
/// <param name="RuleTexts">The rules as found. Only the first one is expanded.</param>
/// <param name="HasUnsupportedParts">The rule cannot be expanded completely. The user may still delete occurrences.</param>
public sealed record RecurrenceSpec(
    RecurrencePattern? Pattern,
    RecurrenceRange? Range,
    IReadOnlyList<string> RuleTexts,
    IReadOnlyList<EventTime> ExtraDates,
    IReadOnlyList<EventTime> ExcludedDates,
    bool HasUnsupportedParts);
