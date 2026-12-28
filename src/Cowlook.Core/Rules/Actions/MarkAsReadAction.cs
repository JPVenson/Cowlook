using System.Text.Json.Serialization;

namespace Cowlook.Core.Rules;

/// <summary>Stores the message as read.</summary>
public sealed record MarkAsReadAction : RuleAction
{
    [JsonIgnore]
    public override string Kind => RuleActionKinds.MarkAsRead;
}
