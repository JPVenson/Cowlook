namespace Cowlook.Contracts;

public sealed record FolderListResponse(IReadOnlyList<FolderSummary> Items);
