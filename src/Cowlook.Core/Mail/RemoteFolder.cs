namespace Cowlook.Core.Mail;

/// <param name="Path">Full name at the server. Identifies the folder there.</param>
/// <param name="SpecialUse">The role the server attributes to it, one of <see cref="FolderRoles"/>, or null.</param>
/// <param name="ChangeToken">Differs whenever something in the folder has changed.</param>
public sealed record RemoteFolder(
    string Path, string Name, string? ParentPath, string? SpecialUse, bool IsSelectable, bool IsShared, int Total, int Unread, string ChangeToken);
