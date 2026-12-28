namespace Cowlook.Contracts;

/// <param name="Items">
/// What is still to come, the nearest first, and then what is over, the latest first. Of a series there is one occurrence: the next one, or
/// the last one if none is to come.
/// </param>
/// <param name="UpcomingCount">How many of them are not over.</param>
/// <param name="IsTruncated">There are more than fit into one answer.</param>
public sealed record EventSearchResult(IReadOnlyList<EventSummary> Items, int UpcomingCount, bool IsTruncated);
