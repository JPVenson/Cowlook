namespace Cowlook.Client.Core.Services;

/// <summary>The order of the favourites of one kind: folders, categories or people.</summary>
public static class FavouriteOrder
{
    /// <summary>Gives something the place of another one. It lands behind it on the way down and before it on the way up, and before it if it is new.</summary>
    /// <param name="all">As stored. What is gone or not there yet is in it too, and keeps its place.</param>
    /// <returns>The same list if nothing changes.</returns>
    public static IReadOnlyList<T> Place<T>(IReadOnlyList<T> all, T item, T target) where T : IEquatable<T>
    {
        var order = all.ToList();
        var (from, to) = (order.IndexOf(item), order.IndexOf(target));
        if (from == to || to < 0)
        {
            return all;
        }

        if (from >= 0)
        {
            order.RemoveAt(from);
        }

        order.Insert(to, item);
        return order;
    }
}
