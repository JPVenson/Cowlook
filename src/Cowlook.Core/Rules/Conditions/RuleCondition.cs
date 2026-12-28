using System.Text.Json.Serialization;

namespace Cowlook.Core.Rules;

/// <summary>One condition or exception of a rule. Several values inside one condition are alternatives.</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(FromCondition), RuleConditionKinds.From)]
[JsonDerivedType(typeof(ToCondition), RuleConditionKinds.To)]
[JsonDerivedType(typeof(SubjectCondition), RuleConditionKinds.Subject)]
[JsonDerivedType(typeof(SenderAddressCondition), RuleConditionKinds.SenderAddress)]
[JsonDerivedType(typeof(RecipientAddressCondition), RuleConditionKinds.RecipientAddress)]
[JsonDerivedType(typeof(HasAttachmentCondition), RuleConditionKinds.HasAttachment)]
[JsonDerivedType(typeof(SizeCondition), RuleConditionKinds.Size)]
[JsonDerivedType(typeof(AllMessagesCondition), RuleConditionKinds.AllMessages)]
[JsonDerivedType(typeof(RecipientIsMeCondition), RuleConditionKinds.RecipientIsMe)]
[JsonDerivedType(typeof(SubjectOrBodyCondition), RuleConditionKinds.SubjectOrBody)]
[JsonDerivedType(typeof(BodyCondition), RuleConditionKinds.Body)]
[JsonDerivedType(typeof(HeaderCondition), RuleConditionKinds.Header)]
public abstract record RuleCondition
{
    /// <summary>One of <see cref="RuleConditionKinds"/>.</summary>
    [JsonIgnore]
    public abstract string Kind { get; }
}
