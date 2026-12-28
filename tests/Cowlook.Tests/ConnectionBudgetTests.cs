using Cowlook.Server.Services.Sync;
using Xunit;

namespace Cowlook.Tests;

public sealed class ConnectionBudgetTests
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(5);

    private readonly CancellationToken _token = TestContext.Current.CancellationToken;
    private readonly ManualClock _clock = new(new(2026, 12, 28, 12, 0, 0, TimeSpan.Zero), TimeZoneInfo.Utc);

    [Fact]
    public async Task Whoever_waits_gets_the_next_connection_that_is_given_back()
    {
        var budget = new ConnectionBudget(2, _clock);
        var asked = 0;
        budget.Wanted += () => asked++;
        var (first, second) = (await budget.TakeAsync(Patience, _token), await budget.TakeAsync(Patience, _token));
        Assert.Equal((0, null), (asked, budget.LastWait));

        var (third, fourth) = (budget.TakeAsync(Patience, _token), budget.TakeAsync(Patience, _token));
        Assert.Equal((2, _clock.GetUtcNow()), (asked, budget.LastWait));
        first!.Dispose();
        first.Dispose();
        Assert.NotNull(await third);
        Assert.False(fourth.IsCompleted);
        second!.Dispose();
        (await fourth)!.Dispose();
        (await third)!.Dispose();
        Assert.Equal(0, budget.Used);
    }

    [Fact]
    public async Task Nobody_waits_for_ever_and_nothing_is_lost()
    {
        var budget = new ConnectionBudget(1, _clock);
        var only = await budget.TakeAsync(Patience, _token);
        var late = budget.TakeAsync(Patience, _token);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(_token);
        var stopped = budget.TakeAsync(Patience, stop.Token);
        await stop.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => stopped);
        _clock.Advance(Patience);
        Assert.Null(await late);

        only!.Dispose();
        Assert.Equal(0, budget.Used);
        Assert.NotNull(await budget.TakeAsync(Patience, _token));
    }

    [Theory]
    [InlineData(1, 0), InlineData(2, 1), InlineData(20, 18), InlineData(400, 360)]
    public void Waiting_for_news_leaves_some_for_work(int limit, int watching)
    {
        var budget = new ConnectionBudget(limit, _clock);
        Assert.Equal(watching, Enumerable.Range(0, limit).Count(_ => budget.TryTakeForWatching() is not null));
    }
}
