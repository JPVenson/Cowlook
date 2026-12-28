using Cowlook.Client.Components.Shell;
using Xunit;

namespace Cowlook.Tests;

public sealed class ShellContextTests
{
    [Fact]
    public void The_frame_stays_covered_until_everybody_has_closed_their_dialog()
    {
        var refreshed = 0;
        var context = Create(() => refreshed++);
        var (page, pane) = (new object(), new object());
        context.Cover(pane, true);
        context.Cover(page, false);
        Assert.True(context.IsCovered);
        context.Cover(page, true);
        context.Cover(pane, false);
        Assert.True(context.IsCovered);
        context.Cover(page, false);
        Assert.Equal((false, 2), (context.IsCovered, refreshed));
    }

    [Fact]
    public async Task A_page_that_goes_late_leaves_the_keys_of_the_next_one_alone()
    {
        var context = Create(() => { });
        var (first, second, pressed) = (new object(), new object(), "");
        context.Enter(first, _ => Press("first"), () => Task.CompletedTask);
        context.Enter(second, _ => Press("second"));
        context.Leave(first);
        await context.Shortcut!(new());
        Assert.Equal("second", pressed);
        Assert.Null(context.Synchronise);
        context.Leave(second);
        Assert.Null(context.Shortcut);

        Task Press(string page)
        {
            pressed = page;
            return Task.CompletedTask;
        }
    }

    private static ShellContext Create(Action refresh) =>
        new((_, _) => { }, (_, _, _) => Task.FromResult(true), _ => Task.FromResult<FolderAnswer?>(null), _ => Task.CompletedTask, refresh);
}
