using System.Security.Cryptography;
using System.Text;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Cowlook.Core.Sessions;

namespace Cowlook.Server.Services;

internal sealed class SessionService(
    ISessionRepository sessions, IUnitOfWork unitOfWork, DataScope dataScope, SessionPolicy policy, TimeProvider clock)
    : ISessionService
{
    public async Task<CreatedSession> CreateAsync(
        PrincipalScope scope, string authenticator, bool isSharedComputer, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var secret = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var session = new SessionDto(SessionId.New(), scope.PrincipalId, authenticator, CreatedAt: now, LastActivityAt: now,
            AbsoluteExpiresAt: now + policy.AbsoluteTimeout, isSharedComputer);

        await using var transaction = await unitOfWork.BeginAsync(cancellationToken);
        var others = 0;
        foreach (var other in await sessions.ListActiveAsync(scope, cancellationToken))
        {
            // Newest first, so the oldest ones make room for the new session.
            var reason = policy.FindExpiry(other, now)
                ?? (++others >= SessionPolicy.MaxSessionsPerPrincipal ? SessionEndReasons.SessionLimit : null);
            if (reason is not null)
            {
                await sessions.EndAsync(scope, other.Id, reason, now, cancellationToken);
            }
        }

        sessions.Add(session, Hash(secret));
        await transaction.CommitAsync(cancellationToken);
        return new(session, secret);
    }

    public async Task<SessionDto?> FindAsync(string secret, CancellationToken cancellationToken)
    {
        if (await sessions.FindActiveBySecretAsync(Hash(secret), cancellationToken) is not { } session)
        {
            return null;
        }

        dataScope.Bind(session.Scope);
        var now = clock.GetUtcNow();
        if (policy.FindExpiry(session, now) is { } reason)
        {
            await sessions.EndAsync(session.Scope, session.Id, reason, now, cancellationToken);
            return null;
        }

        if (now - session.LastActivityAt < SessionPolicy.ActivityInterval)
        {
            return session;
        }

        await sessions.RecordActivityAsync(session.Scope, session.Id, now, cancellationToken);
        return session with { LastActivityAt = now };
    }

    public Task SignOutAsync(SessionDto session, CancellationToken cancellationToken) =>
        sessions.EndAsync(session.Scope, session.Id, SessionEndReasons.SignedOut, clock.GetUtcNow(), cancellationToken);

    public Task SignOutEverywhereAsync(PrincipalScope scope, CancellationToken cancellationToken) =>
        sessions.EndAllAsync(scope, SessionEndReasons.SignedOut, clock.GetUtcNow(), cancellationToken);

    private static byte[] Hash(string secret) => SHA256.HashData(Encoding.UTF8.GetBytes(secret));
}
