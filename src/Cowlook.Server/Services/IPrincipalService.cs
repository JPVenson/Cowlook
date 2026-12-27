using Cowlook.Core.Identifiers;

namespace Cowlook.Server.Services;

public interface IPrincipalService
{
    /// <summary>
    /// Returns the principal of an identity. The first sign-in creates it with its primary account and empty
    /// settings. Afterwards the current request works with the data of this principal.
    /// </summary>
    Task<PrincipalScope> FindOrCreateAsync(SignInIdentity identity, CancellationToken cancellationToken);
}
