using Cowlook.Client.Core.Services;
using Xunit;

namespace Cowlook.Tests;

public sealed class FavouriteOrderTests
{
    [Theory]
    [InlineData("a", "c", "bcad")]
    [InlineData("a", "d", "bcda")]
    [InlineData("d", "b", "adbc")]
    [InlineData("c", "b", "acbd")]
    [InlineData("new", "a", "newabcd")]
    [InlineData("new", "d", "abcnewd")]
    [InlineData("b", "b", "abcd")]
    [InlineData("b", "gone", "abcd")]
    public void A_favourite_gets_the_place_of_the_one_it_is_dropped_on(string item, string target, string expected) =>
        Assert.Equal(expected, string.Concat(FavouriteOrder.Place(["a", "b", "c", "d"], item, target)));

    [Fact]
    public void What_is_not_shown_does_not_stop_the_next_step()
    {
        // The second one is a folder that is gone. "Move down" goes by what somebody sees.
        IReadOnlyList<string> stored = ["first", "gone", "last"];
        Assert.Equal(["gone", "last", "first"], FavouriteOrder.Place(stored, "first", "last"));
        Assert.Equal(["last", "first", "gone"], FavouriteOrder.Place(stored, "last", "first"));
    }
}
