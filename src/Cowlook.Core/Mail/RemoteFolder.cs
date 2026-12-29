namespace Cowlook.Core.Mail;

/// <param name="Path">Full name at the server. Identifies the folder there.</param>
/// <param name="SpecialUse">The role the server attributes to it, one of <see cref="FolderRoles"/>, or null.</param>
/// <param name="UidValidity">Stays the same when the folder is renamed. No two folders of a mailbox have the same at Dovecot.</param>
/// <param name="Separator">Between the names of a path.</param>
/// <param name="Rights">What this person may do in the folder of somebody else. Null where they may do everything, or the server does not say.</param>
/// <param name="ChangeToken">Differs whenever something in the folder has changed. A server without change numbers does not tell about every mark.</param>
public sealed record RemoteFolder(
    string Path, string Name, string? ParentPath, string? SpecialUse, bool IsSelectable, bool IsShared, int Total, int Unread, string ChangeToken,
    long? UidValidity = null, char Separator = '/', FolderRights? Rights = null);
