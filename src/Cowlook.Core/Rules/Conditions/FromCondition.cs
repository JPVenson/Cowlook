using System.Text.Json.Serialization;

namespace Cowlook.Core.Rules;

/// <summary>The sender is one of these addresses. The display name plays no part.</summary>
public sealed record FromCondition(IReadOnlyList<string> Addresses) : RuleCondition
{
    [JsonIgnore]
    public override string Kind => RuleConditionKinds.From;
}
