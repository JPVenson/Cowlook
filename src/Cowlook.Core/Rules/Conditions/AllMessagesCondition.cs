using System.Text.Json.Serialization;

namespace Cowlook.Core.Rules;

/// <summary>Every message. Must be the only condition.</summary>
public sealed record AllMessagesCondition : RuleCondition
{
    [JsonIgnore]
    public override string Kind => RuleConditionKinds.AllMessages;
}
