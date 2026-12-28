using System.Text.Json.Serialization;

namespace Cowlook.Core.Rules;

/// <summary>A text part contains one of these texts.</summary>
public sealed record BodyCondition(IReadOnlyList<string> Values) : RuleCondition
{
    [JsonIgnore]
    public override string Kind => RuleConditionKinds.Body;
}
