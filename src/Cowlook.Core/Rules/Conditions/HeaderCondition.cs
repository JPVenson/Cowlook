using System.Text.Json.Serialization;

namespace Cowlook.Core.Rules;

/// <summary>The header of this name contains one of these texts.</summary>
public sealed record HeaderCondition(string Name, IReadOnlyList<string> Values) : RuleCondition
{
    [JsonIgnore]
    public override string Kind => RuleConditionKinds.Header;
}
