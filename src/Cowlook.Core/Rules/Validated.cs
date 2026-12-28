namespace Cowlook.Core.Rules;

/// <summary>The normalised form of an input and its defects. The value can be used only when there are none.</summary>
public sealed record Validated<T>(T Value, IReadOnlyList<FilterIssue> Issues)
{
    public bool IsValid => Issues.Count == 0;
}
