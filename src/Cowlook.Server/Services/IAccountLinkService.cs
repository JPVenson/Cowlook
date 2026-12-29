using Cowlook.Contracts;
using Cowlook.Core.Credentials;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;

namespace Cowlook.Server.Services;

/// <summary>Mailboxes of other servers that people add to their own (WP-504).</summary>
public interface IAccountLinkService
{
    IReadOnlyList<LinkableServer> ListServers();

    /// <exception cref="RequestRefusedException">The server did not take the password, or the mailbox is there already.</exception>
    /// <exception cref="BackEndUnavailableException">The server does not answer.</exception>
    Task LinkAsync(PrincipalScope scope, AccountLinkRequest request, CancellationToken cancellationToken);

    /// <summary>Adds the mailbox a person has let cowlook into at its provider, or takes over the new consent for one that is here.</summary>
    /// <param name="accountId">The account that needed the consent, or null.</param>
    /// <exception cref="RequestRefusedException">The mailbox stays closed, or it is another one.</exception>
    /// <exception cref="BackEndUnavailableException">The server does not answer.</exception>
    Task AcceptAsync(PrincipalScope scope, Guid? accountId, string backEndId, OAuthGrant grant, CancellationToken cancellationToken);

    /// <inheritdoc cref="LinkAsync"/>
    /// <exception cref="ResourceNotFoundException">The person has not added such an account.</exception>
    Task SetPasswordAsync(PrincipalScope scope, Guid accountId, string password, CancellationToken cancellationToken);

    /// <summary>Removes an added account with everything cowlook has of it. The mailbox itself stays as it is.</summary>
    Task UnlinkAsync(PrincipalScope scope, Guid accountId, CancellationToken cancellationToken);

    /// <summary>The mail server has refused the password. The person is asked for another one, and nobody tries this one again.</summary>
    Task NoteRefusedAsync(AccountScope scope, string grantId, CancellationToken cancellationToken);
}
