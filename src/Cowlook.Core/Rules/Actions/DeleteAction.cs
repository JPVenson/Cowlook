using System.Text.Json.Serialization;

namespace Cowlook.Core.Rules;

/// <summary>Moves the message to the Trash folder.</summary>
public sealed record DeleteAction : RuleAction
{
    [JsonIgnore]
    public override string Kind => RuleActionKinds.Delete;
}
