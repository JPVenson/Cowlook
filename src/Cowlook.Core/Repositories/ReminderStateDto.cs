using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Repositories;

/// <summary>What somebody did with a reminder. It survives a purge of the cache, so it names no id of an event.</summary>
/// <param name="OccurrenceKey">Empty for a single item.</param>
/// <param name="AlarmKey">Shortened by <see cref="UidKey"/>, like the UID.</param>
/// <param name="SnoozedUntil">Null means dismissed.</param>
/// <param name="ExpiresAt">When the row is of no use any more.</param>
public sealed record ReminderStateDto(
    AccountId AccountId, CalendarId CalendarId, string Uid, string OccurrenceKey, string AlarmKey, DateTimeOffset? SnoozedUntil, DateTimeOffset ExpiresAt);
