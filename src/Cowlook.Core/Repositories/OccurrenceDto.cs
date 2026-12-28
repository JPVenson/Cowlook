using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Repositories;

/// <param name="Key">Empty for a single event.</param>
/// <param name="ItemKey">Empty unless the occurrence differs from its series.</param>
public sealed record OccurrenceDto(
    CalendarItemId ItemId,
    AccountId AccountId,
    CalendarId CalendarId,
    string? Uid,
    string Key,
    string ItemKey,
    CalendarTimeDto Start,
    CalendarTimeDto End,
    bool IsRecurring,
    ItemSummaryDto Summary,
    long Change);
