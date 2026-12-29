using Cowlook.Providers.Mailcow.Broker;
using Xunit;

namespace Cowlook.Tests;

/// <summary>What the broker remembers of mailcow's quarantine. QuarantineTests look at the rest.</summary>
public sealed class QuarantineDeskTests
{
    private const string Alice = "alice@example.test";

    [Fact]
    public async Task A_list_that_was_asked_for_before_a_release_does_not_bring_the_message_back()
    {
        var token = TestContext.Current.CancellationToken;
        var (api, clock) = (new FakeMailcowApi(), new TestClock());
        api.Held.Add(new(Alice, new(1, null, "Wanted", DateTimeOffset.UnixEpoch, 9, IsRejected: true, HasVirus: false)));
        using var desk = new QuarantineDesk(api, clock);
        Assert.Single(await desk.ListAsync(Alice, token));

        // mailcow takes its time for the delivery, and somebody looks at the list meanwhile. That answer comes last.
        var (delivery, answer) = (new TaskCompletionSource(), new TaskCompletionSource());
        api.Delays.Enqueue(delivery.Task);
        api.Delays.Enqueue(answer.Task);
        var releasing = desk.ReleaseAsync(Alice, 1, token);
        clock.Advance(TimeSpan.FromMinutes(1));
        var listing = desk.ListAsync(Alice, token);
        delivery.SetResult();
        Assert.True(await releasing);
        answer.SetResult();
        Assert.Single(await listing);
        Assert.Empty(await desk.ListAsync(Alice, token));
    }
}
