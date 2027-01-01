using System.Security.Cryptography;
using System.Text;
using Cowlook.Contracts;
using Cowlook.Core.Errors;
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
            request.Client.Address, BrowserKind.Read(request.Client.UserAgent));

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
            ClientAddress: session.ClientAddress, UserAgent: request.Client.UserAgent));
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

    public async Task<SessionList> ListAsync(SessionDto session, CancellationToken cancellationToken)
    {
        // The sweeper may not have seen yet that a limit has passed.
        var now = clock.GetUtcNow();
        var active = await sessions.ListActiveAsync(session.Scope, cancellationToken);
        return new([.. active.Where(other => other.Id == session.Id || policy.FindExpiry(other, now) is null)
            .OrderByDescending(other => other.Id == session.Id).ThenByDescending(other => other.LastActivityAt)
            .Select(other => new SessionEntry(other.Id.Value, other.CreatedAt, other.LastActivityAt, other.Id == session.Id, other.IsSharedComputer,
                other.Kind?.Browser, other.Kind?.System))]);
    }

    public Task SignOutAsync(SessionDto session, CancellationToken cancellationToken) => TryEndAsync(session.Scope, session.Id, cancellationToken);

    public async Task EndAsync(PrincipalScope scope, Guid sessionId, CancellationToken cancellationToken)
    {
        if (!await TryEndAsync(scope, new(sessionId), cancellationToken))
        {
            throw new ResourceNotFoundException("session");
        }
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

    /// <summary>The app password of the mailbox stays. It goes by itself when nobody of this person is signed in any more.</summary>
    private async Task<bool> TryEndAsync(PrincipalScope scope, SessionId sessionId, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        await using var transaction = await unitOfWork.BeginAsync(cancellationToken);
        if (!await sessions.EndAsync(scope, sessionId, SignInReasons.SignedOut, now, cancellationToken))
        {
            return false;
        }

        audit.Add(new(now, AuditEvents.SessionEnded, SignInReasons.SignedOut, scope.PrincipalId, SessionId: sessionId));
        await transaction.CommitAsync(cancellationToken);
        unlocked.Forget(sessionId);
        hub.Publish(scope.PrincipalId, new(EndedSession: sessionId.Value, EndReason: SignInReasons.SignedOut));
        return true;
    }

    private static byte[] Hash(string secret) => SHA256.HashData(Encoding.UTF8.GetBytes(secret));
}
