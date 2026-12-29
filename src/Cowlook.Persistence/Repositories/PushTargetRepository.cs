using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cowlook.Persistence.Repositories;

internal sealed class PushTargetRepository(CowlookDbContext database) : IPushTargetRepository
{
    public async Task<IReadOnlyList<PushTargetDto>> ListAsync(PrincipalScope scope, CancellationToken cancellationToken) =>
        await Of(scope).Where(row => row.Session!.EndedAt == null).OrderBy(row => row.SessionId)
            .Select(row => new PushTargetDto(new(row.SessionId), new(row.PrincipalId), row.Endpoint, row.Key, row.Secret, row.Zone, row.Language, row.ShowsDetails)).ToArrayAsync(cancellationToken);

    public async Task<bool> PutAsync(PrincipalScope scope, PushTargetDto target, CancellationToken cancellationToken)
    {
        if (!await database.Sessions.AnyAsync(row => row.Id == target.SessionId.Value && row.PrincipalId == scope.PrincipalId.Value && row.EndedAt == null, cancellationToken))
        {
            return false;
        }

        await DeleteAsync(scope, target.SessionId, cancellationToken);
        database.PushTargets.Add(new PushTargetEntity
        {
            SessionId = target.SessionId.Value,
            PrincipalId = scope.PrincipalId.Value,
            Endpoint = target.Endpoint,
            Key = target.Key,
            Secret = target.Secret,
            Zone = target.Zone,
            Language = target.Language,
            ShowsDetails = target.ShowsDetails
        });
        return true;
    }

    public Task DeleteAsync(PrincipalScope scope, SessionId sessionId, CancellationToken cancellationToken) =>
        Of(scope).Where(row => row.SessionId == sessionId.Value).ExecuteDeleteAsync(cancellationToken);

    public async Task<IReadOnlyList<(PrincipalId Principal, string Zone)>> ListPeopleAsync(CancellationToken cancellationToken)
    {
        // Ids of sessions are in the order of time.
        var rows = await database.PushTargets.Unscoped("who is told about news").Where(row => row.Session!.EndedAt == null).OrderByDescending(row => row.SessionId)
            .Select(row => new { row.PrincipalId, row.Zone }).ToArrayAsync(cancellationToken);
        return [.. rows.DistinctBy(row => row.PrincipalId).Select(row => (new PrincipalId(row.PrincipalId), row.Zone))];
    }

    private IQueryable<PushTargetEntity> Of(PrincipalScope scope) => database.PushTargets.Where(row => row.PrincipalId == scope.PrincipalId.Value);
}
