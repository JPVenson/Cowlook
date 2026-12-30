using Cowlook.Server.Services.Sync;
using Xunit;

namespace Cowlook.Tests;

public sealed class RunningWorkTests
{
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Whoever_asks_while_it_runs_gets_the_same_work()
    {
        var work = new RunningWork<int>();
        var end = new TaskCompletionSource();
        var starts = 0;
        Task Start() => work.GetOrStart(1, () =>
        {
            Interlocked.Increment(ref starts);
            return end.Task;
        });
        var first = Start();
        Assert.Same(first, Start());
        await work.GetOrStart(2, () => Task.CompletedTask).WaitAsync(_token);
        end.SetResult();
        await first.WaitAsync(_token);
        Assert.NotSame(first, Start());
        await Start().WaitAsync(_token);
        Assert.InRange(starts, 2, 3);
    }

    [Fact]
    public async Task Work_that_fails_can_start_again()
    {
        var work = new RunningWork<int>();
        await Assert.ThrowsAsync<InvalidOperationException>(() => work.GetOrStart(1, () => throw new InvalidOperationException()));
        var hasRun = false;
        await work.GetOrStart(1, () =>
        {
            hasRun = true;
            return Task.CompletedTask;
        });
        Assert.True(hasRun);
    }

    /// <summary>Work that ended before it was noted once stayed for ever, and the calendars of an added mailbox never came.</summary>
    [Fact]
    public async Task Work_that_ends_at_once_never_stands_in_the_way()
    {
        var work = new RunningWork<int>();
        await Parallel.ForAsync(0, 200_000, new ParallelOptions { MaxDegreeOfParallelism = 32, CancellationToken = _token }, async (key, _) => await work.GetOrStart(key, () => Task.CompletedTask));
        var starts = 0;
        await Parallel.ForAsync(0, 200_000, _token, async (key, _) => await work.GetOrStart(key, () =>
        {
            Interlocked.Increment(ref starts);
            return Task.CompletedTask;
        }));
        Assert.Equal(200_000, starts);
    }
}
