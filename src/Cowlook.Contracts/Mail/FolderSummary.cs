namespace Cowlook.Contracts;

/// <param name="IsShared">It belongs to somebody else, who lets this person see it.</param>
public sealed record FolderSummary(
    Guid Id,
    Guid AccountId,
    string Name,
    Guid? ParentId,
    string? Role,
    int Total,
    int Unread,
    bool IsSelectable = true,
    bool IsShared = false);
