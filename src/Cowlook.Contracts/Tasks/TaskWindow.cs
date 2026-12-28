namespace Cowlook.Contracts;

/// <param name="Total">Tasks of the whole result.</param>
/// <param name="CompletedTotal">With <c>any</c>: how many of them are completed. They come last.</param>
public sealed record TaskWindow(IReadOnlyList<TaskSummary> Items, int Total, int CompletedTotal, int Position, IReadOnlyList<Guid> LoadingCalendarIds);
