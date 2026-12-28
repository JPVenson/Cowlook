using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Repositories;

/// <param name="Key">Empty for the task itself, otherwise a completed occurrence of the series.</param>
public sealed record TaskDto(
    CalendarItemId Id,
    AccountId AccountId,
    CalendarId CalendarId,
    string? Uid,
    string Key,
    bool IsRecurring,
    ItemSummaryDto Summary,
    long Change,
    DateOnly? MyDay,
    double? SortOrder);
