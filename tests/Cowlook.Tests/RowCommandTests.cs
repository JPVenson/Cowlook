using Cowlook.Client.Core.Services;
using Cowlook.Contracts;
using Xunit;

namespace Cowlook.Tests;

/// <summary>What the buttons on a row do, and a finger that pushes it.</summary>
public sealed class RowCommandTests
{
    [Theory]
    [InlineData("read", true, "read", "MarkRead", "setRead", true)]
    [InlineData("read", false, "unread", "MarkUnread", "setRead", false)]
    [InlineData("flag", true, "unflag", "Unflag", "setFlagged", false)]
    [InlineData("flag", false, "flag", "Flag", "setFlagged", true)]
    [InlineData("pin", true, "unpin", "Unpin", "setPinned", false)]
    [InlineData("pin", false, "pin", "Pin", "setPinned", true)]
    public void A_mark_is_set_or_taken_away_as_the_row_needs_it(string choice, bool isOn, string name, string label, string type, bool value)
    {
        var command = RowCommand.For(choice, isOn, isOn, isOn)!;
        Assert.Equal((name, label, new MessageAction(type, value)), (command.Name, command.Label, command.Action));
    }

    [Fact]
    public void Every_choice_has_a_command_except_nothing()
    {
        foreach (var choice in ActionSettings.SwipeChoices.Concat(ActionSettings.RowChoices))
        {
            Assert.Equal(choice == "none", RowCommand.For(choice, true, false, false) is null);
        }

        Assert.Equal(("archive", "delete"), (RowCommand.Of("archive")!.Action!.Type, RowCommand.Of("trash")!.Action!.Type));
        Assert.False(RowCommand.Of("trash")!.Action!.IsPermanent);

        // The folder has to be asked for.
        Assert.Null(RowCommand.Of("move")!.Action);
    }

    [Fact]
    public void A_sign_is_there_for_whatever_a_row_can_ask_for()
    {
        Assert.Equal(["read", "unread"], RowCommand.AllOf("read").Select(command => command.Name));
        Assert.Equal(["trash"], RowCommand.AllOf("trash").Select(command => command.Name));
        Assert.Empty(RowCommand.AllOf("none"));
        Assert.All(ActionSettings.SwipeChoices.SelectMany(RowCommand.AllOf), command => Assert.Equal(command, RowCommand.Of(command.Name)));
    }
}
