using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Repositories;

/// <summary>A folder that a back end listed for the first time.</summary>
/// <param name="RemoteKey">Name of the folder at the back end, unique within the account.</param>
public sealed record NewFolderDto(
    FolderId Id, string RemoteKey, string Name, string? Role, int SortOrder, FolderCountsDto Counts, DateTimeOffset CreatedAt);
