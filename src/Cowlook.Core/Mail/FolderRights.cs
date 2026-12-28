namespace Cowlook.Core.Mail;

/// <summary>The rights of RFC 4314.</summary>
[Flags]
public enum FolderRights
{
    None = 0,
    See = 1 << 0,
    Read = 1 << 1,
    KeepSeen = 1 << 2,
    Flag = 1 << 3,
    Insert = 1 << 4,
    Post = 1 << 5,
    CreateFolders = 1 << 6,
    DeleteFolder = 1 << 7,
    Delete = 1 << 8,
    Expunge = 1 << 9,
    Administer = 1 << 10
}
