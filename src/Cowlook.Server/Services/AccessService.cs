using Cowlook.Contracts;
using Cowlook.Core.Broker;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Cowlook.Server.Services.Operations;
using Cowlook.Server.Services.Sync;

namespace Cowlook.Server.Services;

internal sealed class AccessService(
    ISessionRepository sessions, IAppPasswordRepository passwords, IAuditRepository audit, IUnitOfWork unitOfWork,
    IMailboxEngine engine, ChangeHub hub, RetentionJob retention, TimeProvider clock)
    : IAccessService
{
    /// <summary>The person has ended all access. No constant of the broker, which only does what it is told here.</summary>
    public const string Released = "released";

    public async Task EndAsync(AccountScope scope, string grantId, string grantReason, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var principal = new PrincipalScope(scope.PrincipalId);
        await using var transaction = await unitOfWork.BeginAsync(cancellationToken);
        if (!await passwords.DeleteAsync(scope, grantId, cancellationToken))
        {
            // The person has signed in again meanwhile and holds another one.
            return;
        }

        var reason = grantReason == GrantEndReasons.MailboxUnavailable ? SignInReasons.MailboxUnavailable : SignInReasons.CredentialRejected;
        audit.Add(grantReason == Released
            ? new(now, AuditEvents.AppPasswordReleased, Reason: null, scope.PrincipalId, scope.AccountId)
            : new(now, AuditEvents.AppPasswordEnded, grantReason, scope.PrincipalId, scope.AccountId));
        if (await sessions.EndAllAsync(principal, reason, now, cancellationToken) != 0)
        {
            audit.Add(new(now, AuditEvents.SessionEnded, reason, scope.PrincipalId));
        }

        await transaction.CommitAsync(cancellationToken);
        engine.Drop(scope);
        hub.Publish(scope.PrincipalId, new(EndReason: reason));
        if (grantReason == GrantEndReasons.MailboxUnavailable)
        {
            // Deleted, recreated or switched off: a copy of the mail has no business here any more (D-50).
            retention.Request(scope, AccountCleaner.MailboxGone);
        }
    }
}
