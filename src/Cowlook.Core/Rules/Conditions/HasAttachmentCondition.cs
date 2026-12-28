using System.Text.Json.Serialization;

namespace Cowlook.Core.Rules;

/// <summary>The message has an attachment. Servers may decide by the headers of its parts.</summary>
public sealed record HasAttachmentCondition : RuleCondition
{
    [JsonIgnore]
    public override string Kind => RuleConditionKinds.HasAttachment;
}
