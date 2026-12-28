namespace Cowlook.Core.Calendar;

/// <summary>Bounds of one expansion (architecture/09, 8.3). A rule from a mail is untrusted.</summary>
/// <param name="MaxOccurrences">Occurrences inside the window.</param>
/// <param name="MaxUnmatchedSteps">Consecutive steps of the rule that yield nothing.</param>
public sealed record ExpansionLimits(int MaxOccurrences, int MaxUnmatchedSteps, TimeSpan TimeBudget)
{
    public static readonly ExpansionLimits Default = new(2_000, 1_000, TimeSpan.FromMilliseconds(250));
}
