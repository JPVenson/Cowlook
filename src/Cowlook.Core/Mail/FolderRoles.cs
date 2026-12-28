namespace Cowlook.Core.Mail;

/// <summary>Folders with a meaning of their own. Every other folder has no role.</summary>
public static class FolderRoles
{
    public const string Inbox = "inbox";
    public const string Drafts = "drafts";
    public const string Sent = "sent";
    public const string Archive = "archive";
    public const string Junk = "junk";
    public const string Trash = "trash";

    /// <summary>Where messages wait that somebody wants to see again later. cowlook creates it when it is needed.</summary>
    public const string Snoozed = "snoozed";

    /// <summary>In the order in which they are shown.</summary>
    public static readonly IReadOnlyList<string> All = [Inbox, Snoozed, Drafts, Sent, Archive, Junk, Trash];
}
