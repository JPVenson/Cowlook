using Cowlook.Contracts;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;

namespace Cowlook.Server.Services.Groupware;

/// <summary>Lets others read a calendar at a secret address (architecture/09, section 12.3).</summary>
/// <exception cref="ResourceNotFoundException">The calendar does not exist or belongs to somebody else.</exception>
public interface ICalendarPublishingService
{
    Task<CalendarPublication> GetAsync(PrincipalScope scope, Guid calendarId, CancellationToken cancellationToken);

    Task<CalendarPublication> PublishAsync(PrincipalScope scope, Guid calendarId, CalendarPublicationRequest request, CancellationToken cancellationToken);

    Task WithdrawAsync(PrincipalScope scope, Guid calendarId, CancellationToken cancellationToken);

    /// <summary>What a program gets that comes with the secret.</summary>
    /// <param name="knownVersion">The version it has, or null.</param>
    /// <returns>Null if nothing is published there.</returns>
    Task<PublishedCalendar?> ReadAsync(string secret, string? knownVersion, CancellationToken cancellationToken);
}
