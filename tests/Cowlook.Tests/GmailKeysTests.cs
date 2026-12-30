using Cowlook.Client.Services;
using Microsoft.AspNetCore.Components.Web;
using Xunit;

namespace Cowlook.Tests;

public sealed class GmailKeysTests
{
    [Theory]
    [InlineData("c", "n")]
    [InlineData("j", "ArrowDown")]
    [InlineData("k", "ArrowUp")]
    [InlineData("#", "Delete")]
    [InlineData("!", "j")]
    [InlineData("s", "Insert")]
    [InlineData("I", "q")]
    [InlineData("U", "u")]
    [InlineData("u", "Escape")]
    [InlineData("n", "")]
    [InlineData("e", "e")]
    [InlineData("r", "r")]
    [InlineData("/", "/")]
    [InlineData("ArrowDown", "ArrowDown")]
    public void Keys_are_called_as_in_Outlook(string key, string expected) => Assert.Equal(expected, GmailKeys.Translate(new() { Key = key }).Key);

    [Fact]
    public void A_sign_that_needs_Shift_deletes_nothing_for_good_and_combinations_stay()
    {
        Assert.False(GmailKeys.Translate(new() { Key = "#", ShiftKey = true }).ShiftKey);
        var undo = new KeyboardEventArgs { Key = "c", CtrlKey = true };
        Assert.Same(undo, GmailKeys.Translate(undo));
    }
}
