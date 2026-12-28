namespace Cowlook.Contracts;

/// <param name="Favourites">Folders shown at the top, in this order.</param>
/// <param name="Collapsed">Folders whose subfolders are hidden.</param>
public sealed record FolderSettings(IReadOnlyList<Guid> Favourites, IReadOnlyList<Guid> Collapsed);
