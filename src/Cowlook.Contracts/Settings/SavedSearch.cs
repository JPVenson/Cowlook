namespace Cowlook.Contracts;

/// <summary>A search that stands in the list of folders.</summary>
/// <param name="Search">As somebody has typed it. The client says what can be in it.</param>
/// <param name="FolderId">Where it looks, or null for all folders.</param>
/// <param name="WithSubfolders">It also looks in the folders below that one.</param>
public sealed record SavedSearch(Guid Id, string Name, string Search, Guid? FolderId = null, bool WithSubfolders = false)
{
    public const int MaxCount = 30;
    public const int MaxNameLength = 100;
    public const int MaxSearchLength = 512;
}
