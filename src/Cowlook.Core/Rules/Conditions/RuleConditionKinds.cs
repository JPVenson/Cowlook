namespace Cowlook.Core.Rules;

/// <summary>Ids of the conditions. They are stored, so they are never changed or reused.</summary>
public static class RuleConditionKinds
{
    public const string From = "from";
    public const string To = "to";
    public const string Subject = "subject";
    public const string SenderAddress = "senderAddress";
    public const string RecipientAddress = "recipientAddress";
    public const string HasAttachment = "hasAttachment";
    public const string Size = "size";
    public const string AllMessages = "all";
    public const string RecipientIsMe = "recipientIsMe";
    public const string SubjectOrBody = "subjectOrBody";
    public const string Body = "body";
    public const string Header = "header";
}
