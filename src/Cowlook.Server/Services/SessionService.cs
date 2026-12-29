using System.Security.Cryptography;
using System.Text;
using Cowlook.Contracts;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Cowlook.Core.Sessions;
using Cowlook.Server.Services.Keys;
using Cowlook.Server.Services.Sync;

namespace Cowlook.Server.Services;

internal sealed class SessionService(
    ISessionRepository sessions, IAppPasswordRepository passwords, IAuditRepository audit, IUnitOfWork unitOfWork, DataScope dataScope,
    SessionPolicy policy, ChangeHub hub, CurrentSession current, UnlockedKeys unlocked, TimeProvider clock) : ISessionService
{
    public async Task<CreatedSession> CreateAsync(PrincipalScope scope, SessionRequest request, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var secret = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var session = new SessionDto(SessionId.New(), scope.PrincipalId, request.Authenticator, CreatedAt: now, LastActivityAt: now,
            AbsoluteExpiresAt: now + policy.AbsoluteTimeout, request.IsSharedComputer, EndReason: null,
            request.Client.Address, request.Client.UserAgent);

        await using var transaction = await unitOfWork.BeginAsync(cancellationToken);
        var others = 0;
        foreach (var other in await sessions.ListActiveAsync(scope, cancellationToken))
        {
            // Newest first, so the oldest ones make room for the new session.
            var reason = policy.FindExpiry(other, now)
                ?? (++others >= SessionPolicy.MaxSessionsPerPrincipal ? SignInReasons.SessionLimit : null);
            if (reason is not null)
            {
                await sessions.EndAsync(scope, other.Id, reason, now, cancellationToken);
                audit.Add(new(now, AuditEvents.SessionEnded, reason, scope.PrincipalId, SessionId: other.Id));
            }
        }

        sessions.Add(session, Hash(secret));
        audit.Add(new(now, AuditEvents.SignedIn, PrincipalId: scope.PrincipalId, SessionId: session.Id,
            ClientAddress: session.ClientAddress, UserAgent: session.UserAgent));
        await transaction.CommitAsync(cancellationToken);
        return new(session, secret);
    }

    public async Task<SessionValidation> ValidateAsync(string secret, CancellationToken cancellationToken)
    {
        if (await sessions.FindBySecretAsync(Hash(secret), cancellationToken) is not { } session)
        {
            return new(Session: null);
        }

        if (session.EndReason is { } ended)
        {
            return new(Session: null, ended);
        }

        dataScope.Bind(session.Scope);
        current.Bind(session.Id);
        var now = clock.GetUtcNow();
        if (policy.FindExpiry(session, now) is { } reason)
        {
            await sessions.EndAsync(session.Scope, session.Id, reason, now, cancellationToken);
            return new(Session: null, reason);
        }

        if (now - session.LastActivityAt < SessionPolicy.ActivityInterval)
        {
            return new(session);
        }

        await sessions.RecordActivityAsync(session.Scope, session.Id, now, cancellationToken);
        return new(session with { LastActivityAt = now });
    }

    public async Task SignOutAsync(SessionDto session, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        await using var transaction = await unitOfWork.BeginAsync(cancellationToken);
        await sessions.EndAsync(session.Scope, session.Id, SignInReasons.SignedOut, now, cancellationToken);
        audit.Add(new(now, AuditEvents.SessionEnded, SignInReasons.SignedOut, session.PrincipalId, SessionId: session.Id));
        await transaction.CommitAsync(cancellationToken);
        unlocked.Forget(session.Id);
        hub.Publish(session.PrincipalId, new(EndedSession: session.Id.Value, EndReason: SignInReasons.SignedOut));
    }

    public async Task SignOutEverywhereAsync(PrincipalScope scope, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        await using var transaction = await unitOfWork.BeginAsync(cancellationToken);
        await sessions.EndAllAsync(scope, SignInReasons.SignedOut, now, cancellationToken);
        await passwords.WithdrawAsync(scope, atOnce: false, cancellationToken);
        audit.Add(new(now, AuditEvents.SessionEnded, SignInReasons.SignedOut, scope.PrincipalId));
        await transaction.CommitAsync(cancellationToken);
        unlocked.Forget(scope.PrincipalId);
        hub.Publish(scope.PrincipalId, new(EndReason: SignInReasons.SignedOut));
    }

    private static byte[] Hash(string secret) => SHA256.HashData(Encoding.UTF8.GetBytes(secret));
}
