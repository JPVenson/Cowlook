using Cowlook.Client.Core.Services;
using Cowlook.Contracts;
using Xunit;

namespace Cowlook.Tests;

public sealed class MoveTargetsTests
{
    [Fact]
    public void A_few_folders_are_all_in_the_menu()
    {
        var folders = Folders(9);
        var targets = MoveTargets.Choose(folders, [folders[5].Id], folders[0].Id);
        Assert.Equal((true, 0), (targets.IsComplete, targets.Recent.Count));
        Assert.Equal(folders.Skip(1), targets.Others);
    }

    [Fact]
    public void Of_many_folders_the_last_ones_and_the_usual_ones_are_there()
    {
        var folders = Folders(40);
        folders[30] = folders[30] with { IsSelectable = false };

        // Trash is among the last ones and not named twice. One of them is gone, one cannot take messages, and one is on the screen.
        var targets = MoveTargets.Choose(folders, [folders[2].Id, folders[20].Id, Guid.NewGuid(), folders[30].Id, folders[25].Id], folders[25].Id);
        Assert.False(targets.IsComplete);
        Assert.Equal([folders[2], folders[20]], targets.Recent);
        Assert.Equal([folders[0], folders[1]], targets.Others);
    }

    [Fact]
    public void The_latest_target_comes_first_and_five_are_kept()
    {
        IReadOnlyList<Guid> recent = [];
        Guid[] ids = [.. Enumerable.Range(0, 7).Select(_ => Guid.NewGuid())];
        foreach (var id in ids)
        {
            recent = MoveTargets.Note(recent, id);
        }

        Assert.Equal([ids[6], ids[5], ids[4], ids[3], ids[2]], recent);
        Assert.Equal([ids[4], ids[6], ids[5], ids[3], ids[2]], MoveTargets.Note(recent, ids[4]));
    }

    private static FolderSummary[] Folders(int count) =>
        [.. Enumerable.Range(0, count).Select(index => new FolderSummary(Guid.NewGuid(), Guid.Empty, $"Folder {index}", null, index switch { 0 => "inbox", 1 => "archive", 2 => "trash", _ => null }, 0, 0))];
}
