using System.Diagnostics;

namespace Cowlook.Integration.Tests;

/// <summary>
/// The time as it was at the start plus what has passed since. The clock of a WSL machine steps back every few minutes, and whatever is
/// sorted by time then comes in another order.
/// </summary>
internal sealed class SteadyClock : TimeProvider
{
    private readonly DateTimeOffset _start = DateTimeOffset.UtcNow;
    private readonly long _startedAt = Stopwatch.GetTimestamp();

    public override DateTimeOffset GetUtcNow() => _start + Stopwatch.GetElapsedTime(_startedAt);
}
