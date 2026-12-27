using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Repositories;

public sealed record FolderDto(
    FolderId Id,
    AccountId AccountId,
    string Name,
    FolderId? ParentId,
    string? Role,
    int Total,
    int Unread,
    bool IsSelectable);
