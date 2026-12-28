namespace Cowlook.Contracts;

/// <summary>How often something repeats. It ends never, on a day, or after a number of times.</summary>
/// <param name="Pattern">Null in an answer if another program made a rule that fits none of the patterns. Such a rule stays unless it is replaced.</param>
/// <param name="Until">The last day, inclusive, in the zone of the event.</param>
/// <param name="Count">1 to 999, and not together with <paramref name="Until"/>.</param>
/// <param name="Rule">Only in answers: the rule as it is stored (RFC 5545), for a pattern that is not known here.</param>
public sealed record Recurrence(RecurrencePattern? Pattern = null, DateOnly? Until = null, int? Count = null, string? Rule = null);
