namespace Cowlook.Contracts;

/// <param name="Items">Ordered by start, end and id.</param>
/// <param name="IsTruncated">There is more than fits into one answer, or a rule has too many occurrences.</param>
/// <param name="LoadingCalendarIds">Calendars that are read for the first time right now, so something may be missing.</param>
public sealed record EventWindow(IReadOnlyList<EventSummary> Items, bool IsTruncated, IReadOnlyList<Guid> LoadingCalendarIds);
