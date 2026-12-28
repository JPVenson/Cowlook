using System.Text.Json.Serialization;

namespace Cowlook.Core.Rules;

/// <summary>Stores the message with a flag.</summary>
public sealed record FlagAction : RuleAction
{
    [JsonIgnore]
    public override string Kind => RuleActionKinds.Flag;
}
