using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Repositories;

public interface ICalendarPublicationRepository
{
    /// <summary>Everything the person has published.</summary>
    Task<IReadOnlyList<CalendarPublicationDto>> ListAsync(PrincipalScope scope, CancellationToken cancellationToken);

    /// <summary>Adds it, or takes the place of the one this calendar has.</summary>
    Task PutAsync(CalendarPublicationDto publication, CancellationToken cancellationToken);

    Task DeleteAsync(AccountScope scope, CalendarId calendarId, CancellationToken cancellationToken);

    Task NoteReadAsync(AccountScope scope, CalendarId calendarId, DateTimeOffset at, CancellationToken cancellationToken);

    /// <summary>Whoever has the secret may read, so this lookup tells whose data it is about and cannot ask for a scope.</summary>
    Task<CalendarPublicationDto?> FindBySecretAsync(byte[] secretHash, CancellationToken cancellationToken);
}
