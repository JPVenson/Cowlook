using System.Text.Json.Serialization;

namespace Cowlook.Core.Rules;

/// <summary>The subject contains one of these texts.</summary>
public sealed record SubjectCondition(IReadOnlyList<string> Values) : RuleCondition
{
    [JsonIgnore]
    public override string Kind => RuleConditionKinds.Subject;
}
