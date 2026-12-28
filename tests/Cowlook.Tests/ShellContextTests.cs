using Cowlook.Client.Components.Shell;
using Xunit;

namespace Cowlook.Tests;

public sealed class ShellContextTests
{
    [Fact]
    public async Task A_page_that_goes_late_leaves_the_keys_of_the_next_one_alone()
    {
        var context = new ShellContext((_, _) => { }, (_, _, _) => Task.FromResult(true), _ => Task.FromResult<FolderAnswer?>(null), _ => Task.CompletedTask, () => { });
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
}
