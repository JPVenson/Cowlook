using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Repositories;

public interface IPrincipalRepository
{
    /// <summary>Finds who is signing in. The one principal lookup that happens before a scope exists.</summary>
    Task<PrincipalDto?> FindByIdentityAsync(string backEndId, string subject, CancellationToken cancellationToken);

    /// <exception cref="ResourceNotFoundException">The principal no longer exists.</exception>
    Task<PrincipalDto> GetAsync(PrincipalScope scope, CancellationToken cancellationToken);

    void Add(PrincipalDto principal);

    /// <summary>Removes a person with everything cowlook keeps for them.</summary>
    Task DeleteAsync(PrincipalScope scope, CancellationToken cancellationToken);

    Task RecordSignInAsync(PrincipalScope scope, DateTimeOffset at, CancellationToken cancellationToken);
}
