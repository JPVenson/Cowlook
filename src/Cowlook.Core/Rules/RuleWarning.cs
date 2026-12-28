namespace Cowlook.Core.Rules;

/// <param name="Code">One of <see cref="FilterWarnings"/>.</param>
public sealed record RuleWarning(RuleId RuleId, string Code);
