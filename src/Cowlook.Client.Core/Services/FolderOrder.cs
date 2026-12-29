using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <summary>The order of folders by hand (specs/ui-02, section 7.5). It counts among the own folders of the same parent.</summary>
public static class FolderOrder
{
    /// <summary>Folders with a role have their fixed place, and those of others stay as their owner has them.</summary>
    public static bool CanPlace(FolderSummary folder) => folder is { Role: null, IsShared: false };

    /// <returns>The folders among which this one can be moved, with itself, as they are listed.</returns>
    public static IReadOnlyList<FolderSummary> LevelOf(IReadOnlyList<FolderSummary> folders, FolderSummary folder) =>
        CanPlace(folder) ? [.. folders.Where(other => CanPlace(other) && (other.AccountId, other.ParentId) == (folder.AccountId, folder.ParentId))] : [];

    /// <returns>A folder and everything below it that has messages.</returns>
    public static IReadOnlyList<Guid> Within(IReadOnlyList<FolderSummary> folders, Guid folderId)
    {
        var children = folders.ToLookup(folder => folder.ParentId);
        var found = new List<Guid>();
        Add(folders.Where(folder => folder.Id == folderId));
        return found;

        void Add(IEnumerable<FolderSummary> level)
        {
            foreach (var folder in level)
            {
                if (folder.IsSelectable)
                {
                    found.Add(folder.Id);
                }

                Add(children[folder.Id]);
            }
        }
    }

    /// <param name="index">Where the folder shall be when it is taken out of its level and put in again.</param>
    /// <returns>All folders in their new order, or null if nothing changes.</returns>
    public static IReadOnlyList<FolderSummary>? Place(IReadOnlyList<FolderSummary> folders, Guid folderId, int index)
    {
        if (folders.FirstOrDefault(folder => folder.Id == folderId) is not { } moved || LevelOf(folders, moved) is not { Count: > 1 } level)
        {
            return null;
        }

        var arranged = level.Where(folder => folder.Id != folderId).ToList();
        arranged.Insert(Math.Clamp(index, 0, arranged.Count), moved);
        if (arranged.SequenceEqual(level))
        {
            return null;
        }

        // The folders of a level swap the places they have in the whole list, so nothing else moves.
        var places = level.Select(folder => folder.Id).ToHashSet();
        var next = new Queue<FolderSummary>(arranged);
        return [.. folders.Select(folder => places.Contains(folder.Id) ? next.Dequeue() with { IsPlaced = true } : folder)];
    }
}
