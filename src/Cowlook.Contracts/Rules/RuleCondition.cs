using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <summary>A condition or an exception. Several values in one of them are alternatives.</summary>
/// <param name="Type">A constant of <see cref="RuleConditionTypes"/>. It decides which of the other members count.</param>
/// <param name="Addresses">For <c>from</c> and <c>to</c>.</param>
/// <param name="Values">Texts for <c>subject</c>, <c>subjectOrBody</c>, <c>body</c>, <c>senderAddress</c>, <c>recipientAddress</c> and <c>header</c>.</param>
/// <param name="Name">Of the header, for <c>header</c>.</param>
/// <param name="Scope">For <c>recipientIsMe</c>: where the own address stands.</param>
/// <param name="MinBytes">For <c>size</c>, inclusive.</param>
/// <param name="MaxBytes">For <c>size</c>, inclusive.</param>
public sealed record RuleCondition(
    [AllowedValues(RuleConditionTypes.From, RuleConditionTypes.To, RuleConditionTypes.RecipientIsMe, RuleConditionTypes.Subject,
        RuleConditionTypes.SubjectOrBody, RuleConditionTypes.Body, RuleConditionTypes.SenderAddress, RuleConditionTypes.RecipientAddress,
        RuleConditionTypes.Header, RuleConditionTypes.HasAttachment, RuleConditionTypes.Size, RuleConditionTypes.All)] string Type,
    IReadOnlyList<string>? Addresses = null,
    IReadOnlyList<string>? Values = null,
    string? Name = null,
    string? Scope = null,
    long? MinBytes = null,
    long? MaxBytes = null);
