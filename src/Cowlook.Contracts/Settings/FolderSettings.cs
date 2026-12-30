namespace Cowlook.Contracts;

/// <param name="Favourites">Folders shown at the top, in this order.</param>
/// <param name="Collapsed">Folders whose subfolders are hidden.</param>
/// <param name="Searches">Searches shown above the folders, in this order.</param>
/// <param name="Colours">Folders with a colour of their own.</param>
/// <param name="People">People shown with the favourite folders, in this order.</param>
public sealed record FolderSettings(IReadOnlyList<Guid> Favourites, IReadOnlyList<Guid> Collapsed, IReadOnlyList<SavedSearch> Searches, IReadOnlyList<FolderColour>? Colours = null,
    IReadOnlyList<FavouritePerson>? People = null);
