using System.Text.Json.Serialization;

namespace Cowlook.Core.Rules;

/// <summary>Size of the whole message in bytes. Both bounds are inclusive, and at least one is set.</summary>
public sealed record SizeCondition(long? MinBytes = null, long? MaxBytes = null) : RuleCondition
{
    [JsonIgnore]
    public override string Kind => RuleConditionKinds.Size;
}
