using System.Text.Json.Serialization;

namespace Cowlook.Core.Rules;

/// <summary>The subject or a text part contains one of these texts.</summary>
public sealed record SubjectOrBodyCondition(IReadOnlyList<string> Values) : RuleCondition
{
    [JsonIgnore]
    public override string Kind => RuleConditionKinds.SubjectOrBody;
}
