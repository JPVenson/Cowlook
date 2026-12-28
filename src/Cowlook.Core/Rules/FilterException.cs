namespace Cowlook.Core.Rules;

/// <summary>An expected failure of a filter operation. The message contains no secret and no text of a user.</summary>
public sealed class FilterException(FilterError error, string message, Exception? inner = null) : Exception(message, inner)
{
    public FilterError Error { get; } = error;

    /// <summary>The state at the server, for the errors that depend on it.</summary>
    public FilterSnapshot? Current { get; init; }

    public IReadOnlyList<FilterIssue> Issues { get; init; } = [];

    /// <summary>What the mail server wrote about a refused script. Never to be interpreted as markup.</summary>
    public string? ServerText { get; init; }

    /// <summary>Line of the refused script.</summary>
    public int? Line { get; init; }

    /// <summary>The rule that produced this line, or null for a setting or an unknown line.</summary>
    public RuleId? RuleId { get; init; }

    public bool IsRetryable => Error == FilterError.BackendUnavailable;

    /// <summary>Reports all defects at once, under the error that has to be solved first.</summary>
    public static void ThrowIfAny(IReadOnlyList<FilterIssue> issues)
    {
        if (issues.Count != 0)
        {
            var error = issues.Min(issue => issue.Error);
            throw new FilterException(error, $"The filter has {issues.Count} defects, the first is '{issues.First(issue => issue.Error == error).Code}'.")
            {
                Issues = issues
            };
        }
    }
}
