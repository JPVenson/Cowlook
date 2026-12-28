using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Repositories;

public interface IIdentityRepository
{
    /// <summary>The default first, then the others by address.</summary>
    Task<IReadOnlyList<IdentityDto>> ListAsync(PrincipalScope scope, CancellationToken cancellationToken);

    /// <summary>Adds an identity or replaces the one with the same id. A new default takes the mark from the old one.</summary>
    Task PutAsync(AccountScope scope, IdentityDto identity, CancellationToken cancellationToken);

    Task DeleteAsync(AccountScope scope, Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<SignatureDto>> ListSignaturesAsync(PrincipalScope scope, CancellationToken cancellationToken);

    Task PutSignatureAsync(AccountScope scope, SignatureDto signature, CancellationToken cancellationToken);

    Task DeleteSignatureAsync(AccountScope scope, Guid id, CancellationToken cancellationToken);
}
