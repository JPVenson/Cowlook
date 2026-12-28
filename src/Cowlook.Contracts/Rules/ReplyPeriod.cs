namespace Cowlook.Contracts;

/// <summary>When the automatic reply answers.</summary>
/// <param name="Start">Null for "already".</param>
/// <param name="End">Null for "until further notice".</param>
public sealed record ReplyPeriod(DateTimeOffset? Start = null, DateTimeOffset? End = null)
{
    public bool Includes(DateTimeOffset time) => (Start is null || time >= Start) && (End is null || time < End);
}
