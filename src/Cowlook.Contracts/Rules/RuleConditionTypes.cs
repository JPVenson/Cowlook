namespace Cowlook.Contracts;

/// <summary>Values of <see cref="RuleCondition.Type"/>. They are stored at the mail server, so they never change.</summary>
public static class RuleConditionTypes
{
    public const string From = "from";
    public const string To = "to";
    public const string RecipientIsMe = "recipientIsMe";
    public const string Subject = "subject";
    public const string SubjectOrBody = "subjectOrBody";
    public const string Body = "body";
    public const string SenderAddress = "senderAddress";
    public const string RecipientAddress = "recipientAddress";
    public const string Header = "header";
    public const string HasAttachment = "hasAttachment";
    public const string Size = "size";

    /// <summary>Every message. Stands alone.</summary>
    public const string All = "all";
}
