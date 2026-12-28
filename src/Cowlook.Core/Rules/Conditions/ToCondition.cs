using System.Text.Json.Serialization;

namespace Cowlook.Core.Rules;

/// <summary>One of these addresses is in To or Cc. Blind copies are invisible to the mail server's filter.</summary>
public sealed record ToCondition(IReadOnlyList<string> Addresses) : RuleCondition
{
    [JsonIgnore]
    public override string Kind => RuleConditionKinds.To;
}
