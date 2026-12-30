using Cowlook.Contracts;

namespace Cowlook.Core.Broker;

/// <summary>
/// The process that holds mailcow's administration key (D-102). No call names a mailbox: a grant stands for the one whose
/// owner has signed in.
/// </summary>
public interface IBroker
{
    /// <summary>Redeems the one-time code of a sign-in at mailcow.</summary>
    /// <param name="held">Every grant whose password the server has.</param>
    /// <exception cref="SignInRefusedException">There is a reason not to let the person in.</exception>
    Task<BrokerSignIn> SignInAsync(string code, IReadOnlyCollection<string> held, CancellationToken cancellationToken);

    /// <summary>Tells the broker what the server holds, and learns which grants have ended.</summary>
    /// <exception cref="BrokerUnavailableException">The broker cannot be asked.</exception>
    Task<GrantSync> SyncAsync(IReadOnlyCollection<string> held, CancellationToken cancellationToken);

    /// <summary>Asks whether a password that a mail server refused should still work.</summary>
    /// <exception cref="BrokerUnavailableException">The broker cannot be asked.</exception>
    Task<GrantCheck> CheckAsync(string grantId, CancellationToken cancellationToken);

    /// <summary>Reads name and sender permissions of the mailbox behind a grant.</summary>
    /// <exception cref="BrokerUnavailableException">The broker cannot be asked, or mailcow did not answer it.</exception>
    Task<MailboxDetails> GetMailboxAsync(string grantId, CancellationToken cancellationToken);

    /// <summary>What mailcow has held back for the mailbox behind a grant. Empty if the grant is over or the operator shows nobody the quarantine.</summary>
    /// <exception cref="BrokerUnavailableException">The broker cannot be asked, or mailcow did not answer it.</exception>
    Task<IReadOnlyList<QuarantinedMessage>> ListQuarantineAsync(string grantId, CancellationToken cancellationToken);

    /// <returns>Null if there is no such message for the mailbox.</returns>
    /// <exception cref="BrokerUnavailableException">The broker cannot be asked, or mailcow did not answer it.</exception>
    Task<QuarantinedContent?> ReadQuarantinedAsync(string grantId, int id, CancellationToken cancellationToken);

    /// <summary>Has a message delivered, unless it carries a virus.</summary>
    /// <returns>False if there is no such message for the mailbox.</returns>
    /// <exception cref="BrokerUnavailableException">The broker cannot be asked, or mailcow did not answer it.</exception>
    Task<bool> ReleaseQuarantinedAsync(string grantId, int id, CancellationToken cancellationToken);

    /// <inheritdoc cref="ReleaseQuarantinedAsync"/>
    Task<bool> DeleteQuarantinedAsync(string grantId, int id, CancellationToken cancellationToken);

    /// <summary>The temporary addresses of the mailbox behind a grant. Empty if the grant is over or the operator offers none.</summary>
    /// <exception cref="BrokerUnavailableException">The broker cannot be asked, or mailcow did not answer it.</exception>
    Task<IReadOnlyList<TemporaryAddress>> ListTemporaryAddressesAsync(string grantId, CancellationToken cancellationToken);

    /// <summary>Has mailcow make up another address.</summary>
    /// <returns>All of them, or null if the mailbox has too many already or none are offered.</returns>
    /// <exception cref="BrokerUnavailableException">The broker cannot be asked, or mailcow did not answer it.</exception>
    Task<IReadOnlyList<TemporaryAddress>?> AddTemporaryAddressAsync(string grantId, TemporaryAddressTerm term, CancellationToken cancellationToken);

    /// <summary>Gives an address another end, counted from now.</summary>
    /// <returns>False if the mailbox has no such address.</returns>
    /// <exception cref="BrokerUnavailableException">The broker cannot be asked, or mailcow did not answer it.</exception>
    Task<bool> ChangeTemporaryAddressAsync(string grantId, string address, TemporaryAddressTerm term, CancellationToken cancellationToken);

    /// <inheritdoc cref="ChangeTemporaryAddressAsync"/>
    Task<bool> DeleteTemporaryAddressAsync(string grantId, string address, CancellationToken cancellationToken);

    /// <summary>What can be booked in the domain of the mailbox behind a grant. Empty if the grant is over.</summary>
    /// <exception cref="BrokerUnavailableException">The broker cannot be asked, or mailcow did not answer it.</exception>
    Task<IReadOnlyList<BookableRoom>> ListRoomsAsync(string grantId, CancellationToken cancellationToken);

    /// <summary>Mail mailcow fetches for the mailbox behind a grant, and from where it can. Empty if the grant is over.</summary>
    /// <exception cref="BrokerUnavailableException">The broker cannot be asked, or mailcow did not answer it.</exception>
    Task<MailFetchList> ListFetchesAsync(string grantId, CancellationToken cancellationToken);

    /// <returns>False if the server is not released for the mailbox, the same mail is fetched already, or there are too many.</returns>
    /// <exception cref="BrokerUnavailableException">The broker cannot be asked, or mailcow did not answer it.</exception>
    Task<bool> AddFetchAsync(string grantId, MailFetchRequest request, CancellationToken cancellationToken);

    /// <returns>False if nothing with this number is fetched for the mailbox.</returns>
    /// <exception cref="BrokerUnavailableException">The broker cannot be asked, or mailcow did not answer it.</exception>
    Task<bool> ChangeFetchAsync(string grantId, int id, MailFetchPatch patch, CancellationToken cancellationToken);

    /// <inheritdoc cref="ChangeFetchAsync"/>
    Task<bool> DeleteFetchAsync(string grantId, int id, CancellationToken cancellationToken);

    /// <summary>What mailcow does with mail for the mailbox behind a grant.</summary>
    /// <returns>Null if the grant is over or the operator does not offer it.</returns>
    /// <exception cref="BrokerUnavailableException">The broker cannot be asked, or mailcow did not answer it.</exception>
    Task<MailProtection?> FindProtectionAsync(string grantId, CancellationToken cancellationToken);

    /// <returns>False if a sender cannot be listed: it is no address, or there are too many.</returns>
    /// <exception cref="BrokerUnavailableException">The broker cannot be asked, or mailcow did not answer it.</exception>
    Task<bool> ChangeProtectionAsync(string grantId, MailProtectionPatch patch, CancellationToken cancellationToken);

    /// <summary>Gives a grant up. mailcow forgets the app password.</summary>
    /// <exception cref="BrokerUnavailableException">The broker cannot be asked.</exception>
    Task ReleaseAsync(string grantId, CancellationToken cancellationToken);
}
