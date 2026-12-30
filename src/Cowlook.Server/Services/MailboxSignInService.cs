using Cowlook.Contracts;
using Cowlook.Core.Broker;
using Cowlook.Core.Configuration;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Cowlook.Server.Services.Sync;

namespace Cowlook.Server.Services;

internal sealed class MailboxSignInService(
    IAppPasswordRepository passwords, IAccountRepository accounts, ISessionRepository sessions, IAuditRepository audit, IUnitOfWork unitOfWork,
    IPrincipalService principals, ISessionService sessionService, IMailboxEngine engine, AppPasswordProtector protector, BackEndOptions backEnd,
    TimeProvider clock) : IMailboxSignInService
{
    public async Task<CreatedSession> SignInAsync(BrokerSignIn accepted, SessionRequest request, CancellationToken cancellationToken)
    {
        var scope = await principals.FindOrCreateAsync(new(backEnd.Id, backEnd.Type, accepted.Mailbox, accepted.Mailbox,
            accepted.DisplayName, accepted.DisplayName, accepted.MailboxCreatedAt), cancellationToken);
        try
        {
            return await SignInAsync(scope, accepted, request, cancellationToken);
        }
        catch (DuplicateKeyException)
        {
            // A second browser of the same person stored the same app password a moment earlier.
            return await SignInAsync(scope, accepted, request, cancellationToken);
        }
    }

    private async Task<CreatedSession> SignInAsync(
        PrincipalScope scope, BrokerSignIn accepted, SessionRequest request, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var account = (await accounts.ListAsync(scope, cancellationToken)).Single(account => account.IsPrimary).Scope;
        await using var transaction = await unitOfWork.BeginAsync(cancellationToken);
        var stored = await passwords.FindAsync(account, cancellationToken);
        var isReplaced = stored?.GrantId != accepted.GrantId || stored.IsWithdrawn;
        if (isReplaced)
        {
            if (accepted.Password is null)
            {
                // The row disappeared while the broker was asked. The next attempt gets a new app password.
                throw new SignInRefusedException(SignInReasons.TemporarilyUnavailable);
            }

            if (stored is not null)
            {
                // Whoever holds an older session got it with an access that mailcow has taken away (D-103).
                await passwords.DeleteAsync(account, stored.GrantId, cancellationToken);
                await sessions.EndAllAsync(scope, SignInReasons.CredentialRejected, now, cancellationToken);
            }

            passwords.Add(new(accepted.GrantId, account, protector.Protect(accepted.Password), now));
            audit.Add(new(now, AuditEvents.AppPasswordCreated, PrincipalId: scope.PrincipalId, AccountId: account.AccountId));
        }

        var created = await sessionService.CreateAsync(scope, request, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        if (isReplaced)
        {
            // Connections with the former app password are of no use any more, and nobody waits because an attempt without one has failed.
            engine.Drop(account);
        }

        engine.NotePresence(scope);
        return created;
    }
}
