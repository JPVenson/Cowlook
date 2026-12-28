using System.Text.Json.Serialization;

namespace Cowlook.Core.Rules;

/// <summary>Sends the message on unchanged. It also stays in the mailbox.</summary>
public sealed record RedirectToAction(IReadOnlyList<string> Recipients) : RuleAction
{
    [JsonIgnore]
    public override string Kind => RuleActionKinds.RedirectTo;
}
