namespace Cowlook.Tests;

/// <summary>Nobody waits for a short pause in a test. The timer for midnight stays as it is.</summary>
internal sealed class HurriedClock : TimeProvider
{
    private TimeSpan _ahead;

    public override DateTimeOffset GetUtcNow() => new DateTimeOffset(2026, 12, 27, 12, 0, 0, TimeSpan.Zero) + _ahead;

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
        base.CreateTimer(callback, state, dueTime < TimeSpan.FromMinutes(5) ? TimeSpan.Zero : dueTime, period);

    public void Advance(TimeSpan elapsed) => _ahead += elapsed;
}
