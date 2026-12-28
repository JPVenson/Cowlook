using Cowlook.Core.Calendar;

namespace Cowlook.Providers.Dav.Recurrence;

/// <summary>Counts what an expansion may still do. A hostile rule ends here and not in a busy processor.</summary>
internal sealed class ExpansionBudget(ExpansionLimits limits, TimeProvider clock)
{
    private const int ChecksPerClockRead = 64;

    private readonly long _startedAt = clock.GetTimestamp();
    private int _misses;
    private int _checks;

    public bool IsExhausted { get; private set; }

    /// <summary>A step of the rule yielded nothing.</summary>
    /// <returns>False if the expansion has to stop.</returns>
    public bool Miss()
    {
        IsExhausted |= ++_misses > limits.MaxUnmatchedSteps;
        return Continue();
    }

    /// <summary>The rule yielded something.</summary>
    /// <returns>False if the expansion has to stop.</returns>
    public bool Hit()
    {
        _misses = 0;
        return Continue();
    }

    private bool Continue()
    {
        if (++_checks % ChecksPerClockRead == 0)
        {
            IsExhausted |= clock.GetElapsedTime(_startedAt) > limits.TimeBudget;
        }

        return !IsExhausted;
    }
}
