namespace Cowlook.Contracts;

/// <param name="Examined">How many messages of the folder were looked at.</param>
/// <param name="Matched">How many of them the rule applies to.</param>
/// <param name="MessageIds">The newest 10,000 of those.</param>
/// <param name="IsComplete">False while the server still reads the folder and does not know all of its messages.</param>
public sealed record RuleMatches(int Examined, int Matched, IReadOnlyList<Guid> MessageIds, bool IsComplete);
