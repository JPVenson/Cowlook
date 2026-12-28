namespace Cowlook.Contracts;

/// <summary>With whom somebody shares one of their mail folders.</summary>
public sealed record FolderShareList(IReadOnlyList<FolderShare> Items);
