namespace Cowlook.Contracts;

/// <summary>Values of <see cref="RuleAction.Type"/>. They are stored at the mail server, so they never change.</summary>
public static class RuleActionTypes
{
    public const string MoveToFolder = "moveToFolder";
    public const string CopyToFolder = "copyToFolder";

    /// <summary>Into the trash.</summary>
    public const string Delete = "delete";

    public const string MarkAsRead = "markAsRead";
    public const string Flag = "flag";

    /// <summary>Puts a label on.</summary>
    public const string Categorize = "categorize";

    public const string MarkAsJunk = "markAsJunk";

    /// <summary>Sends the message on unchanged. It also stays in the mailbox.</summary>
    public const string RedirectTo = "redirectTo";
}
