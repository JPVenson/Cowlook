namespace Cowlook.Contracts;

/// <param name="Items">In display order.</param>
/// <param name="Views">Open tasks of each view over all lists: <c>myDay</c>, <c>important</c>, <c>planned</c>, <c>assigned</c> and <c>all</c>.</param>
public sealed record TaskListResponse(IReadOnlyList<TaskListSummary> Items, IReadOnlyDictionary<string, int> Views);
