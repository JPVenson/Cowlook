using Cowlook.Core.Providers;
using NodaTime;

namespace Cowlook.Core.Calendar;

/// <summary>Calendars that several people of one server use. The same goes for task lists, which are calendars there.</summary>
/// <exception cref="ProviderException">The server failed or refused.</exception>
public interface ICalendarSharing
{
    Task<IReadOnlyList<CalendarGrant>> ListGrantsAsync(string calendarKey, CancellationToken cancellationToken);

    /// <summary>Gives somebody exactly these rights. It can be repeated.</summary>
    /// <param name="person">Null for everybody without an entry of their own. Servers do not check whether there is such a person.</param>
    Task SetGrantAsync(string calendarKey, string? person, CalendarRights rights, CancellationToken cancellationToken);

    /// <summary>Removes the entry. What everybody may do applies again.</summary>
    Task RemoveGrantAsync(string calendarKey, string person, CancellationToken cancellationToken);

    /// <summary>Looks whether somebody has a mailbox at this server.</summary>
    /// <returns>Their name, or null if there is nobody with this address.</returns>
    Task<string?> FindPersonAsync(string address, CancellationToken cancellationToken);

    /// <summary>The calendars of a colleague that this account may see.</summary>
    Task<IReadOnlyList<RemoteCalendar>> ListOfferedAsync(string owner, CancellationToken cancellationToken);

    /// <summary>Puts a calendar of a colleague among those of this account. It can be repeated.</summary>
    /// <param name="offeredKey">Of <see cref="ListOfferedAsync"/>.</param>
    Task SubscribeAsync(string owner, string offeredKey, CancellationToken cancellationToken);

    /// <summary>Takes a calendar of a colleague out of the list. Nothing in it changes.</summary>
    Task UnsubscribeAsync(string calendarKey, CancellationToken cancellationToken);

    /// <summary>When people are busy, without a word about what they do. Anybody at the server may ask.</summary>
    /// <returns>One for each address, in the same order.</returns>
    Task<IReadOnlyList<PersonBusyPeriods>> ListBusyAsync(IReadOnlyList<string> addresses, Interval window, CancellationToken cancellationToken);
}
