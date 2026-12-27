namespace Cowlook.Contracts;

public sealed record FolderSummary(
    Guid Id,
    Guid AccountId,
    string Name,
    Guid? ParentId,
    string? Role,
    int Total,
    int Unread,
    bool IsSelectable = true);
