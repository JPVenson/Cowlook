using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Credentials;

public interface IBackEndCredentialProvider
{
    /// <returns>The credential, or null if there is no access any more.</returns>
    /// <exception cref="BackEndUnavailableException">The provider that gives out access tokens does not answer.</exception>
    Task<BackEndCredential?> FindAsync(AccountScope scope, CancellationToken cancellationToken, CredentialUse use = CredentialUse.Mail);
}
