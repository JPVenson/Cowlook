namespace Cowlook.Contracts;

/// <summary>Where to look: in folders, or in the result of a search.</summary>
public sealed record MessageScope([IdList(200)] IReadOnlyList<Guid>? FolderIds = null, Guid? SearchId = null);
