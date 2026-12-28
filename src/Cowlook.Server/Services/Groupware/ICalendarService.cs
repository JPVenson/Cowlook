using Cowlook.Contracts;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;

namespace Cowlook.Server.Services.Groupware;

/// <summary>The calendars and task lists of a person.</summary>
/// <exception cref="ResourceNotFoundException">The calendar does not exist or belongs to somebody else.</exception>
public interface ICalendarService
{
    Task<CalendarListResponse> ListAsync(PrincipalScope scope, CancellationToken cancellationToken);

    Task<CalendarSummary> CreateAsync(PrincipalScope scope, CalendarCreateRequest request, CancellationToken cancellationToken);

    Task<CalendarSummary> ChangeAsync(PrincipalScope scope, Guid id, CalendarChangeRequest request, CancellationToken cancellationToken);

    /// <summary>Deletes a calendar with everything in it, for good.</summary>
    Task DeleteAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken);

    /// <summary>Compares calendars and address books with the server now, and waits for a while.</summary>
    Task<CalendarRefreshResponse> RefreshAsync(PrincipalScope scope, CancellationToken cancellationToken);
}
