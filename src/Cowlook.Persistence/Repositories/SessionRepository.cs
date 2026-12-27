using System.Linq.Expressions;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cowlook.Persistence.Repositories;

/// <remarks>Sessions are not tracked by a change counter, so single statements write them directly.</remarks>
internal sealed class SessionRepository(CowlookDbContext database) : ISessionRepository
{
    private static readonly Expression<Func<SessionEntity, SessionDto>> ToDto = row => new SessionDto(
        new SessionId(row.Id), new PrincipalId(row.PrincipalId), row.Authenticator, row.CreatedAt, row.LastActivityAt,
        row.AbsoluteExpiresAt, row.IsSharedComputer);

    public Task<SessionDto?> FindActiveBySecretAsync(ReadOnlyMemory<byte> secretHash, CancellationToken cancellationToken)
    {
        var hash = secretHash.ToArray();
        return database.Sessions.Unscoped("whose cookie is this")
            .Where(row => row.SecretHash == hash && row.EndedAt == null)
            .Select(ToDto).SingleOrDefaultAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<SessionDto>> ListActiveAsync(PrincipalScope scope, CancellationToken cancellationToken) =>
        await Active(scope).OrderByDescending(row => row.CreatedAt).ThenByDescending(row => row.Id)
            .Select(ToDto).ToArrayAsync(cancellationToken);

    public void Add(SessionDto session, ReadOnlyMemory<byte> secretHash) => database.Sessions.Add(new SessionEntity
    {
        Id = session.Id.Value,
        PrincipalId = session.PrincipalId.Value,
        Authenticator = session.Authenticator,
        SecretHash = secretHash.ToArray(),
        CreatedAt = session.CreatedAt,
        LastActivityAt = session.LastActivityAt,
        AbsoluteExpiresAt = session.AbsoluteExpiresAt,
        IsSharedComputer = session.IsSharedComputer
    });

    public Task RecordActivityAsync(
        PrincipalScope scope, SessionId sessionId, DateTimeOffset at, CancellationToken cancellationToken) =>
        Active(scope).Where(row => row.Id == sessionId.Value && row.LastActivityAt < at)
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.LastActivityAt, at), cancellationToken);

    public Task EndAsync(
        PrincipalScope scope, SessionId sessionId, string reason, DateTimeOffset at, CancellationToken cancellationToken) =>
        EndAsync(Active(scope).Where(row => row.Id == sessionId.Value), reason, at, cancellationToken);

    public Task EndAllAsync(PrincipalScope scope, string reason, DateTimeOffset at, CancellationToken cancellationToken) =>
        EndAsync(Active(scope), reason, at, cancellationToken);

    private IQueryable<SessionEntity> Active(PrincipalScope scope) =>
        database.Sessions.Where(row => row.PrincipalId == scope.PrincipalId.Value && row.EndedAt == null);

    private static Task<int> EndAsync(
        IQueryable<SessionEntity> sessions, string reason, DateTimeOffset at, CancellationToken cancellationToken) =>
        sessions.ExecuteUpdateAsync(set => set
            .SetProperty(row => row.EndedAt, at).SetProperty(row => row.EndReason, reason), cancellationToken);
}
