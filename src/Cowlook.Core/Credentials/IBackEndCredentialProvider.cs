using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Credentials;

public interface IBackEndCredentialProvider
{
    /// <returns>The credential, or null if there is no access any more.</returns>
    Task<BackEndCredential?> FindAsync(AccountScope scope, CancellationToken cancellationToken);
}
