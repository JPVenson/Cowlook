namespace Cowlook.Contracts;

/// <param name="IsShared">It belongs to somebody else, who lets this person see it.</param>
/// <param name="CanMarkRead">The owner of a shared folder has allowed it, as the next three.</param>
/// <param name="CanFlag">Flags, categories and pins.</param>
/// <param name="CanInsert">Messages can be moved or copied into it.</param>
/// <param name="CanDelete">Messages can be deleted, or moved out of it.</param>
/// <param name="IsPlaced">Its place among the folders of the same parent was chosen by hand.</param>
/// <param name="CanDeliver">Rules can put arriving mail into it. For a shared folder that is a right of its own.</param>
public sealed record FolderSummary(
    Guid Id,
    Guid AccountId,
    string Name,
    Guid? ParentId,
    string? Role,
    int Total,
    int Unread,
    bool IsSelectable = true,
    bool IsShared = false,
    bool CanMarkRead = true,
    bool CanFlag = true,
    bool CanInsert = true,
    bool CanDelete = true,
    bool IsPlaced = false,
    bool CanDeliver = true);
