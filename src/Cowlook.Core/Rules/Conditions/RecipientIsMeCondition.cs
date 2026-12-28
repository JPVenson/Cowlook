using System.Text.Json.Serialization;

namespace Cowlook.Core.Rules;

/// <summary>Where the account's own addresses appear.</summary>
public sealed record RecipientIsMeCondition(RecipientScope Scope) : RuleCondition
{
    [JsonIgnore]
    public override string Kind => RuleConditionKinds.RecipientIsMe;
}
