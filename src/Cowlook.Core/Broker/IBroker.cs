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

    /// <summary>Gives a grant up. mailcow forgets the app password.</summary>
    /// <exception cref="BrokerUnavailableException">The broker cannot be asked.</exception>
    Task ReleaseAsync(string grantId, CancellationToken cancellationToken);
}
