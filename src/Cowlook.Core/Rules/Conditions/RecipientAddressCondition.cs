using System.Text.Json.Serialization;

namespace Cowlook.Core.Rules;

/// <summary>An address in To or Cc contains one of these texts.</summary>
public sealed record RecipientAddressCondition(IReadOnlyList<string> Values) : RuleCondition
{
    [JsonIgnore]
    public override string Kind => RuleConditionKinds.RecipientAddress;
}
