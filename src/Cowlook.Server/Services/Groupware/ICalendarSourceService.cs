using Cowlook.Contracts;
using Cowlook.Core.Identifiers;

namespace Cowlook.Server.Services.Groupware;

/// <summary>Calendars from the web and from other servers that a person adds to an account.</summary>
public interface ICalendarSourceService
{
    /// <summary>Reads the source once and stores it only if that works.</summary>
    Task<CalendarSourceSummary> CreateAsync(PrincipalScope scope, CalendarSourceCreateRequest request, CancellationToken cancellationToken);

    /// <inheritdoc cref="CreateAsync"/>
    Task<CalendarSourceSummary> ChangeAsync(PrincipalScope scope, Guid id, CalendarSourceChangeRequest request, CancellationToken cancellationToken);

    /// <summary>Forgets the source and its calendars. Nothing changes where they come from.</summary>
    Task DeleteAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken);
}
