namespace Cowlook.Core.Rules;

/// <summary>
/// Conditions, exceptions and actions for incoming mail. The rule applies when the conditions hold and no exception does.
/// </summary>
public sealed record MailRule
{
    /// <summary><c>default</c> for a new rule.</summary>
    public required RuleId Id { get; init; }

    public required string Name { get; init; }

    public required bool Enabled { get; init; }

    /// <summary>How the conditions are combined. Exceptions are always alternatives.</summary>
    public required RuleMatch Match { get; init; }

    public required IReadOnlyList<RuleCondition> Conditions { get; init; }

    public required IReadOnlyList<RuleCondition> Exceptions { get; init; }

    public required IReadOnlyList<RuleAction> Actions { get; init; }

    /// <summary>Ends the evaluation of all later rules and of the previous script.</summary>
    public required bool StopProcessing { get; init; }
}
