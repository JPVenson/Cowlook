using Cowlook.Contracts;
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

    /// <inheritdoc cref="LinkAsync"/>
    /// <exception cref="ResourceNotFoundException">The person has not added such an account.</exception>
    Task SetPasswordAsync(PrincipalScope scope, Guid accountId, string password, CancellationToken cancellationToken);

    /// <summary>Removes an added account with everything cowlook has of it. The mailbox itself stays as it is.</summary>
    Task UnlinkAsync(PrincipalScope scope, Guid accountId, CancellationToken cancellationToken);

    /// <summary>The mail server has refused the password. The person is asked for another one, and nobody tries this one again.</summary>
    Task NoteRefusedAsync(AccountScope scope, string grantId, CancellationToken cancellationToken);
}
