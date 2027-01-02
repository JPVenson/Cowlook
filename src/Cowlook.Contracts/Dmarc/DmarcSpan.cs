namespace Cowlook.Contracts;

/// <summary>A day, or a week in a long period.</summary>
/// <param name="Days">1 or 7.</param>
public sealed record DmarcSpan(DateOnly Begin, int Days, long Passed, long Failed);
