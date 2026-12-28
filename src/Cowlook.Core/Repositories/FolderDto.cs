using Cowlook.Core.Identifiers;
using Cowlook.Core.Mail;

namespace Cowlook.Core.Repositories;

/// <param name="Path">Full name at the mail server.</param>
/// <param name="Role">One of <see cref="FolderRoles"/>, or null.</param>
/// <param name="Cursor">How far the folder has been read, or null if nobody has looked into it yet.</param>
/// <param name="ContentChange">Counter value of the last change of its messages, back-filling included.</param>
/// <param name="Rights">See <see cref="RemoteFolder"/>.</param>
/// <param name="SyncedToken">The server's change token of the last complete reading.</param>
/// <param name="IsPlaced">The person has chosen its place among the folders of the same parent.</param>
public sealed record FolderDto(
    FolderId Id,
    AccountId AccountId,
    string Name,
    FolderId? ParentId,
    string? Role,
    int Total,
    int Unread,
    bool IsSelectable,
    bool IsShared,
    string Path,
    FolderCursor? Cursor,
    long ContentChange,
    string? SyncedToken,
    FolderRights? Rights = null,
    bool IsPlaced = false);
