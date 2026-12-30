using Cowlook.Contracts;
using Cowlook.Providers.Mailcow.Broker;
using Xunit;

namespace Cowlook.Tests;

public sealed class RoomDeskTests
{
    [Fact]
    public async Task People_see_what_their_own_domain_has_and_mailcow_is_not_asked_every_time()
    {
        var token = TestContext.Current.CancellationToken;
        var (api, clock) = (new FakeMailcowApi(), new TestClock());
        api.Resources.AddRange([new("van@example.test", "example.test", "Van", "thing"), new("Room1@example.test", "example.test", "Harbour room", "location"), new("room@other.test", "other.test", "Secret room", "location")]);
        using var desk = new RoomDesk(api, clock);
        Assert.Equal([new BookableRoom("Room1@example.test", "Harbour room", "room"), new("van@example.test", "Van", "resource")], await desk.ListAsync("alice@example.test", token));
        Assert.Equal("Secret room", Assert.Single(await desk.ListAsync("zoe@Other.test", token)).Name);
        Assert.Empty(await desk.ListAsync("ann@third.test", token));
        Assert.Equal(["resources"], api.Calls);

        api.Resources.Clear();
        clock.Advance(TimeSpan.FromMinutes(5));
        Assert.Empty(await desk.ListAsync("alice@example.test", token));
    }
}
