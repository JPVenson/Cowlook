using Cowlook.Core.Mail;

namespace Cowlook.Core.Repositories;

/// <summary>A folder as the server lists it, with the role cowlook gives it.</summary>
/// <param name="Rights">See <see cref="RemoteFolder"/>.</param>
public sealed record ListedFolderDto(
    string Path, string Name, string? ParentPath, string? Role, bool IsSelectable, bool IsShared, int Total, int Unread, int SortOrder,
    FolderRights? Rights = null);
