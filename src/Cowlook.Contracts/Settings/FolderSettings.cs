namespace Cowlook.Contracts;

/// <param name="Favourites">Folders shown at the top, in this order.</param>
/// <param name="Collapsed">Folders whose subfolders are hidden.</param>
/// <param name="Searches">Searches shown above the folders, in this order.</param>
/// <param name="Colours">Folders with a colour of their own.</param>
/// <param name="People">People shown with the favourite folders, in this order.</param>
/// <param name="Categories">Keywords of categories shown with the favourite folders, in this order. One that does not exist any more is left out on the screen.</param>
public sealed record FolderSettings(IReadOnlyList<Guid> Favourites, IReadOnlyList<Guid> Collapsed, IReadOnlyList<SavedSearch> Searches, IReadOnlyList<FolderColour>? Colours = null,
    IReadOnlyList<FavouritePerson>? People = null, IReadOnlyList<string>? Categories = null)
{
    public const int MaxFavourites = 30;
}
