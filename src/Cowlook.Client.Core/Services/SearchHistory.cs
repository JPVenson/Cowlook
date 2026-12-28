namespace Cowlook.Client.Core.Services;

public sealed class SearchHistory : ISearchHistory
{
    private const int MaxItems = 6;

    public SearchHistory(ClientSession session) => session.Ended += Clear;

    public IReadOnlyList<string> Items { get; private set; } = [];

    public void Add(string search)
    {
        search = search.Trim();
        if (search.Length > 1)
        {
            // Somebody who types on makes a longer search out of a shorter one.
            Items = [search, .. Items.Where(item => !search.StartsWith(item, StringComparison.CurrentCultureIgnoreCase)).Take(MaxItems - 1)];
        }
    }

    public void Clear() => Items = [];
}
