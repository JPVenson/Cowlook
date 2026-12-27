using System.Data.Common;
using Cowlook.Persistence;
using Cowlook.Server.Configuration;
using Cowlook.Server.Services;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Cowlook.Tests;

public sealed class SingleInstanceGuardTests
{
    [Fact]
    public async Task An_outage_is_survived_and_a_second_server_ends_this_one()
    {
        var instanceLock = new ScriptedLock(() => true, () => throw new Outage(), () => throw new Outage(), () => true, () => false);
        using var application = new FakeApplication();
        using var guard = new SingleInstanceGuard(
            instanceLock, application, new ImpatientClock(), NullLogger<SingleInstanceGuard>.Instance);
        var exitCode = Environment.ExitCode;
        try
        {
            await guard.StartAsync(TestContext.Current.CancellationToken);
            await guard.ExecuteTask!.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            Assert.True(application.IsStopped);
            Assert.Equal(0, instanceLock.Remaining);
            Assert.Equal(ExitCodes.Unavailable, Environment.ExitCode);
        }
        finally
        {
            Environment.ExitCode = exitCode;
        }
    }

    private sealed class Outage : DbException;

    private sealed class ScriptedLock(params Func<bool>[] answers) : ISingleInstanceLock
    {
        private readonly Queue<Func<bool>> _answers = new(answers);

        public int Remaining => _answers.Count;

        public Task<bool> HoldAsync(CancellationToken cancellationToken) => Task.FromResult(_answers.Dequeue()());
    }

    /// <summary>Lets timers fire at once.</summary>
    private sealed class ImpatientClock : TimeProvider
    {
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
            base.CreateTimer(callback, state, TimeSpan.FromMilliseconds(1), TimeSpan.FromMilliseconds(1));
    }

    private sealed class FakeApplication : IHostApplicationLifetime, IDisposable
    {
        private readonly CancellationTokenSource _stopping = new();

        public bool IsStopped => _stopping.IsCancellationRequested;
        public CancellationToken ApplicationStarted => CancellationToken.None;
        public CancellationToken ApplicationStopping => _stopping.Token;
        public CancellationToken ApplicationStopped => CancellationToken.None;

        public void StopApplication() => _stopping.Cancel();

        public void Dispose() => _stopping.Dispose();
    }
}
