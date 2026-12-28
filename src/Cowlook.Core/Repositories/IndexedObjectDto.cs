using Cowlook.Core.Calendar;
using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Repositories;

/// <summary>An object of a calendar with everything that was read from its text.</summary>
/// <param name="Id">The id it has or is meant to get. Null keeps the one that is stored for the key, or makes a new one.</param>
/// <param name="Uid">Shortened by <see cref="UidKey"/>.</param>
/// <param name="SeriesEnd">Null together with <paramref name="IsRecurring"/> means that there is no end.</param>
/// <param name="ExpandedUntil">Null if all occurrences are stored.</param>
/// <param name="IndexedWith">Version of the code and of the time zones that made the rows.</param>
public sealed record IndexedObjectDto(
    CalendarItemId? Id,
    string RemoteKey,
    string? RemoteVersion,
    string Raw,
    string? Uid,
    bool IsTask,
    ParseStatus Status,
    bool IsRecurring,
    DateTimeOffset? FirstStart,
    DateTimeOffset? SeriesEnd,
    DateTimeOffset? ExpandedUntil,
    string IndexedWith,
    IReadOnlyList<IndexedItemDto> Items,
    IReadOnlyList<IndexedOccurrenceDto> Occurrences);
