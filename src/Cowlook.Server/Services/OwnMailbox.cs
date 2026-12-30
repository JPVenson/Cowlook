using Cowlook.Contracts;
using Cowlook.Core.Broker;
using Cowlook.Core.Configuration;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;

namespace Cowlook.Server.Services;

/// <summary>The way to what mailcow keeps for the mailbox somebody has signed in with: the grant the broker wants to hear, and the log of what was changed there.</summary>
internal sealed class OwnMailbox(
    IAccountRepository accounts, IAppPasswordRepository passwords, IAuditRepository audit, IUnitOfWork unitOfWork, MailServers servers, TimeProvider clock)
{
    /// <exception cref="ResourceNotFoundException">There is no such account.</exception>
    /// <exception cref="RequestRefusedException">The operator does not offer it for this account, or the access to the mailbox has ended.</exception>
    public async Task<(AccountScope Account, string GrantId)> FindAsync(PrincipalScope scope, Guid accountId, Func<MailcowOptions, bool> isOffered, CancellationToken cancellationToken)
    {
        var account = (await accounts.ListAsync(scope, cancellationToken)).FirstOrDefault(account => account.Id.Value == accountId) ?? throw new ResourceNotFoundException("account");
        return account.BackEndId != servers.Own.Id || !isOffered(servers.Own.Mailcow) ? throw new RequestRefusedException(ProblemCodes.UnsupportedByAccount)
            : (account.Scope, (await passwords.FindAsync(account.Scope, cancellationToken))?.GrantId ?? throw new RequestRefusedException(ProblemCodes.AccessEnded));
    }

    /// <exception cref="BackEndUnavailableException">mailcow or the broker did not answer.</exception>
    public static async Task<T> AskAsync<T>(Func<Task<T>> ask)
    {
        try
        {
            return await ask();
        }
        catch (BrokerUnavailableException exception)
        {
            throw new BackEndUnavailableException("mailcow did not answer.", exception);
        }
    }

    /// <summary>Whoever asks later who has done that finds it in the log. It has happened, so nothing stops the note.</summary>
    public async Task NoteAsync(AccountScope account, string name, string detail)
    {
        await using var transaction = await unitOfWork.BeginAsync(CancellationToken.None);
        audit.Add(new(clock.GetUtcNow(), name, PrincipalId: account.PrincipalId, AccountId: account.AccountId, Detail: detail));
        await transaction.CommitAsync(CancellationToken.None);
    }
}
