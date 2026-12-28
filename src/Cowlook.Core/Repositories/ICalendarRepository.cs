using Cowlook.Core.Identifiers;
using Cowlook.Core.Providers;

namespace Cowlook.Core.Repositories;

public interface ICalendarRepository
{
    /// <summary>Every calendar of the person in display order.</summary>
    Task<IReadOnlyList<CalendarDto>> ListAsync(PrincipalScope scope, CancellationToken cancellationToken);

    /// <summary>
    /// Makes the calendars those the server has listed. One that is gone loses its content but keeps its id for the case that it
    /// comes back.
    /// </summary>
    /// <param name="ids">Ids that new calendars have to get, by key. The others get one of their own.</param>
    /// <param name="preferences">The first choice for each key that nobody has a preference for yet.</param>
    Task ReplaceAllAsync(AccountScope scope, IReadOnlyList<ListedCalendarDto> calendars, IReadOnlyDictionary<string, CalendarId> ids,
        IReadOnlyDictionary<string, CalendarPreferenceDto> preferences, DateTimeOffset now, CancellationToken cancellationToken);

    Task SetPreferenceAsync(AccountScope scope, CalendarId id, CalendarPreferenceDto preference, CancellationToken cancellationToken);

    /// <param name="checkpoint">Null makes the next pass compare everything.</param>
    /// <param name="comparedAt">Null keeps the stored time.</param>
    Task SetCheckpointAsync(
        AccountScope scope, CalendarId id, SyncCheckpoint? checkpoint, DateTimeOffset? comparedAt, CancellationToken cancellationToken);
}
