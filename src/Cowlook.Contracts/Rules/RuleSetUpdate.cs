namespace Cowlook.Contracts;

/// <summary>All rules in their order. What is not in the list is deleted.</summary>
/// <param name="IncludePrevious">Whether the previous filters keep running after these rules. Null leaves the switch as it is.</param>
public sealed record RuleSetUpdate([NoNulls] IReadOnlyList<RuleEntry> Items, bool? IncludePrevious = null);
