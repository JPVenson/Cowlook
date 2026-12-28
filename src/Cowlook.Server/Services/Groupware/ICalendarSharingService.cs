using Cowlook.Contracts;
using Cowlook.Core.Identifiers;

namespace Cowlook.Server.Services.Groupware;

/// <summary>Calendars and task lists that several people use.</summary>
/// <exception cref="Core.Errors.ResourceNotFoundException">The person has no such calendar or account.</exception>
/// <exception cref="Core.Providers.ProviderException">The calendar server failed or refused.</exception>
public interface ICalendarSharingService
{
    Task<CalendarShareList> ListAsync(PrincipalScope scope, Guid calendarId, CancellationToken cancellationToken);

    Task<CalendarShareList> ShareAsync(PrincipalScope scope, Guid calendarId, CalendarShareRequest request, CancellationToken cancellationToken);

    Task<CalendarShareList> UnshareAsync(PrincipalScope scope, Guid calendarId, string person, CancellationToken cancellationToken);

    /// <summary>What a colleague lets this person see.</summary>
    Task<SharedCalendarList> ListSharedAsync(PrincipalScope scope, Guid accountId, string owner, CancellationToken cancellationToken);

    /// <summary>Adds a calendar of a colleague. It goes again when it is deleted, which leaves the calendar itself alone.</summary>
    Task<CalendarSummary> AddSharedAsync(PrincipalScope scope, SharedCalendarRequest request, CancellationToken cancellationToken);

    /// <summary>When people of this mail server are busy.</summary>
    Task<BusyTimes> ListBusyAsync(PrincipalScope scope, BusyQuery query, CancellationToken cancellationToken);
}
