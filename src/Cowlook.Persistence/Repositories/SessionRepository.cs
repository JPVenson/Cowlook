using System.Linq.Expressions;
using Cowlook.Core.Identifiers;
using Cowlook.Contracts;
using Cowlook.Core.Repositories;
using Cowlook.Core.Sessions;
using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cowlook.Persistence.Repositories;

/// <remarks>Sessions are not tracked by a change counter, so single statements write them directly.</remarks>
internal sealed class SessionRepository(CowlookDbContext database) : ISessionRepository
{
    private static readonly Expression<Func<SessionEntity, SessionDto>> ToDto = row => new SessionDto(
        new SessionId(row.Id), new PrincipalId(row.PrincipalId), row.Authenticator, row.CreatedAt, row.LastActivityAt,
        row.AbsoluteExpiresAt, row.IsSharedComputer, row.EndReason, row.ClientAddress, new BrowserKind(row.Browser, row.System));

    public Task<SessionDto?> FindBySecretAsync(ReadOnlyMemory<byte> secretHash, CancellationToken cancellationToken)
    {
        var hash = secretHash.ToArray();
        return database.Sessions.Unscoped("whose cookie is this")
            .Where(row => row.SecretHash == hash)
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
        IsSharedComputer = session.IsSharedComputer,
        ClientAddress = session.ClientAddress,
        Browser = session.Kind?.Browser,
        System = session.Kind?.System
    });

    public Task RecordActivityAsync(
        PrincipalScope scope, SessionId sessionId, DateTimeOffset at, CancellationToken cancellationToken) =>
        Active(scope).Where(row => row.Id == sessionId.Value && row.LastActivityAt < at)
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.LastActivityAt, at), cancellationToken);

    public async Task<bool> EndAsync(
        PrincipalScope scope, SessionId sessionId, string reason, DateTimeOffset at, CancellationToken cancellationToken) =>
        await EndAsync(Active(scope).Where(row => row.Id == sessionId.Value), reason, at, cancellationToken) != 0;

    public async Task<IReadOnlyList<SessionDto>> EndExpiredAsync(
        SessionPolicy policy, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var idleSince = now - policy.IdleTimeout;
        var sharedIdleSince = now - SessionPolicy.SharedComputerIdleTimeout;
        var rows = await database.Sessions.FromSql($"""
            UPDATE auth.session SET ended_at = {now},
                end_reason = CASE WHEN absolute_expires_at <= {now} THEN {SignInReasons.Absolute} ELSE {SignInReasons.Idle} END
            WHERE ended_at IS NULL AND (absolute_expires_at <= {now}
                OR last_activity_at <= CASE WHEN is_shared_computer THEN {sharedIdleSince} ELSE {idleSince} END)
            RETURNING *
            """).Unscoped("sessions past a time limit").AsNoTracking().ToArrayAsync(cancellationToken);
        return [.. rows.Select(ToDto.Compile())];
    }

    public Task DeleteEndedAsync(DateTimeOffset before, CancellationToken cancellationToken) =>
        database.Sessions.Unscoped("sessions that ended long ago").Where(row => row.EndedAt < before).ExecuteDeleteAsync(cancellationToken);

    public Task<int> EndAllAsync(PrincipalScope scope, string reason, DateTimeOffset at, CancellationToken cancellationToken) =>
        EndAsync(Active(scope), reason, at, cancellationToken);

    private IQueryable<SessionEntity> Active(PrincipalScope scope) =>
        database.Sessions.Where(row => row.PrincipalId == scope.PrincipalId.Value && row.EndedAt == null);

    private static Task<int> EndAsync(
        IQueryable<SessionEntity> sessions, string reason, DateTimeOffset at, CancellationToken cancellationToken) =>
        sessions.ExecuteUpdateAsync(set => set
            .SetProperty(row => row.EndedAt, at).SetProperty(row => row.EndReason, reason), cancellationToken);
}
