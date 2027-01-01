namespace Cowlook.Contracts;

/// <summary>A list replaces the old one as a whole.</summary>
public sealed record FolderSettingsPatch(IReadOnlyList<Guid>? Favourites = null, IReadOnlyList<Guid>? Collapsed = null, IReadOnlyList<SavedSearch>? Searches = null,
    IReadOnlyList<FolderColour>? Colours = null, IReadOnlyList<FavouritePerson>? People = null, IReadOnlyList<string>? Categories = null);
