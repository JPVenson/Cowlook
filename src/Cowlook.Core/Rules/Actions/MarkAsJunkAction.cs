using System.Text.Json.Serialization;

namespace Cowlook.Core.Rules;

/// <summary>Moves the message to the Junk folder. The spam filter does not learn from it.</summary>
public sealed record MarkAsJunkAction : RuleAction
{
    [JsonIgnore]
    public override string Kind => RuleActionKinds.MarkAsJunk;
}
