namespace Cowlook.Contracts;

/// <param name="SortOrder">As in <see cref="TaskSummary"/>: a value between those of the new neighbours.</param>
public sealed record TaskPlacement([NotEmptyId] Guid TaskId, double SortOrder);
