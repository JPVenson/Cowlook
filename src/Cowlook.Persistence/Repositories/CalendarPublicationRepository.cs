using System.Linq.Expressions;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cowlook.Persistence.Repositories;

internal sealed class CalendarPublicationRepository(CowlookDbContext database) : ICalendarPublicationRepository
{
    private static readonly Expression<Func<CalendarPublicationEntity, CalendarPublicationDto>> ToDto = row => new(
        new AccountScope(new PrincipalId(row.Account!.PrincipalId), new AccountId(row.AccountId)), new CalendarId(row.CalendarId), row.SecretHash, row.ProtectedSecret, row.Detail, row.Language, row.CreatedAt, row.ReadAt);

    public async Task<IReadOnlyList<CalendarPublicationDto>> ListAsync(PrincipalScope scope, CancellationToken cancellationToken) =>
        await database.CalendarPublications.Where(row => row.Account!.PrincipalId == scope.PrincipalId.Value).OrderBy(row => row.CalendarId).Select(ToDto).ToArrayAsync(cancellationToken);

    public async Task PutAsync(CalendarPublicationDto publication, CancellationToken cancellationToken)
    {
        await DeleteAsync(publication.Account, publication.CalendarId, cancellationToken);
        database.CalendarPublications.Add(new()
        {
            AccountId = publication.Account.AccountId.Value,
            CalendarId = publication.CalendarId.Value,
            SecretHash = publication.SecretHash,
            ProtectedSecret = publication.ProtectedSecret,
            Detail = publication.Detail,
            Language = publication.Language,
            CreatedAt = publication.CreatedAt,
            ReadAt = publication.ReadAt
        });
    }

    public Task DeleteAsync(AccountScope scope, CalendarId calendarId, CancellationToken cancellationToken) =>
        Of(scope).Where(row => row.CalendarId == calendarId.Value).ExecuteDeleteAsync(cancellationToken);

    public Task NoteReadAsync(AccountScope scope, CalendarId calendarId, DateTimeOffset at, CancellationToken cancellationToken) =>
        Of(scope).Where(row => row.CalendarId == calendarId.Value).ExecuteUpdateAsync(set => set.SetProperty(row => row.ReadAt, at), cancellationToken);

    public Task<CalendarPublicationDto?> FindBySecretAsync(byte[] secretHash, CancellationToken cancellationToken) =>
        database.CalendarPublications.Unscoped("whose calendar is published there").Where(row => row.SecretHash == secretHash).Select(ToDto).SingleOrDefaultAsync(cancellationToken);

    private IQueryable<CalendarPublicationEntity> Of(AccountScope scope) =>
        database.CalendarPublications.Where(row => row.AccountId == scope.AccountId.Value && row.Account!.PrincipalId == scope.PrincipalId.Value);
}
