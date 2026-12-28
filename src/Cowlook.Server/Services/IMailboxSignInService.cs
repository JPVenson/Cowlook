using Cowlook.Core.Broker;

namespace Cowlook.Server.Services;

/// <summary>The last step of every sign-in: the mailbox is known and may be used.</summary>
public interface IMailboxSignInService
{
    /// <summary>Stores a new app password and creates the session, both or neither.</summary>
    /// <exception cref="SignInRefusedException">There is a reason not to let the person in.</exception>
    Task<CreatedSession> SignInAsync(BrokerSignIn accepted, SessionRequest request, CancellationToken cancellationToken);
}
