using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Mail;

namespace Cowlook.Server.Services.Sync;

/// <summary>Keeps the mailboxes of people who are here connected and up to date, and does their work at the mail server.</summary>
public interface IMailboxEngine
{
    /// <summary>Somebody is here. Their accounts connect, and stay connected for a while after the last call.</summary>
    void NotePresence(PrincipalScope scope);

    /// <summary>
    /// Who wants to hear of new mail while they are not here. Their accounts stay connected as long as nobody else needs the connection. After
    /// that they are looked at from time to time, as those of everybody else.
    /// </summary>
    void SetAwaited(IReadOnlySet<PrincipalId> people);

    /// <summary>Runs work on the connection of an account, one piece after the other.</summary>
    /// <param name="work">Gets the connection and the services of a scope that sees this account only.</param>
    /// <exception cref="BackEndUnavailableException">The mail server cannot be reached.</exception>
    Task<T> RunAsync<T>(AccountScope scope, JobPriority priority, Func<IMailStore, IServiceProvider, Task<T>> work, CancellationToken cancellationToken);

    /// <summary>Looks for changes now instead of waiting for the server to report them.</summary>
    /// <param name="wantsFresh">Somebody is looking for something new, for example a folder a colleague has just shared.</param>
    void RequestSync(AccountScope scope, bool wantsFresh = false);

    /// <summary>Somebody has scrolled to the end of what is known of a folder.</summary>
    void RequestOlder(AccountScope scope, FolderId folderId);

    /// <summary>Forgets everything about an account whose access has ended or changed.</summary>
    void Drop(AccountScope scope);

    /// <summary>The same, but when this returns nothing of the account is read or stored any more.</summary>
    Task DropAsync(AccountScope scope);

    AccountActivity GetActivity(AccountId accountId);

    /// <summary>What every connected account is doing.</summary>
    IReadOnlyList<AccountActivity> ListActivities();

    /// <summary>Accounts of people who are here, as far as their mail server answers.</summary>
    IReadOnlyList<AccountScope> ListPresentAccounts();
}
