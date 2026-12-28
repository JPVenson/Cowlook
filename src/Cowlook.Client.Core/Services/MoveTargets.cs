using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <summary>Which folders the menu for moving names (specs/ui-02, section 6.8). With few folders it is all of them.</summary>
/// <param name="Recent">Where something was moved to, the latest first.</param>
/// <param name="Others">All other folders, or only the usual ones if there are too many for a menu.</param>
/// <param name="IsComplete">Nothing is left out, so the folders can be shown as the tree they are.</param>
public sealed record MoveTargets(IReadOnlyList<FolderSummary> Recent, IReadOnlyList<FolderSummary> Others, bool IsComplete)
{
    private const int MostRecent = 5;

    /// <summary>More of them would be a list to search and no menu.</summary>
    private const int MostShown = 15;
    private static readonly string[] Usual = ["inbox", "archive", "trash"];

    /// <param name="current">The folder on the screen, to which nothing can be moved.</param>
    public static MoveTargets Choose(IReadOnlyList<FolderSummary> folders, IReadOnlyList<Guid> recent, Guid? current)
    {
        var possible = folders.Where(folder => folder.IsSelectable && folder.Id != current).ToList();
        if (possible.Count <= MostShown)
        {
            return new([], possible, IsComplete: true);
        }

        var last = recent.Select(id => possible.Find(folder => folder.Id == id)).OfType<FolderSummary>().ToList();
        return new(last, [.. possible.Where(folder => !folder.IsShared && Usual.Contains(folder.Role) && !last.Contains(folder))], IsComplete: false);
    }

    public static IReadOnlyList<Guid> Note(IReadOnlyList<Guid> recent, Guid target) => [.. recent.Where(id => id != target).Prepend(target).Take(MostRecent)];
}
