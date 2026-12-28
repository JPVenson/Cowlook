using System.Text.Json.Serialization;

namespace Cowlook.Core.Rules;

/// <summary>The address of the sender contains one of these texts.</summary>
public sealed record SenderAddressCondition(IReadOnlyList<string> Values) : RuleCondition
{
    [JsonIgnore]
    public override string Kind => RuleConditionKinds.SenderAddress;
}
