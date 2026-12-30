using Cowlook.Contracts;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;

namespace Cowlook.Server.Services;

/// <summary>The spam filter of the mail server and the protected ways of mail, for one mailbox (architecture/02, section 5.7).</summary>
/// <exception cref="ResourceNotFoundException">There is no such account.</exception>
/// <exception cref="RequestRefusedException">The operator does not offer it, or a sender cannot be listed.</exception>
/// <exception cref="BackEndUnavailableException">mailcow did not answer.</exception>
public interface IProtectionService
{
    Task<MailProtection> GetAsync(PrincipalScope scope, Guid accountId, CancellationToken cancellationToken);

    /// <returns>Everything as it is afterwards.</returns>
    Task<MailProtection> ChangeAsync(PrincipalScope scope, Guid accountId, MailProtectionPatch patch, CancellationToken cancellationToken);
}
