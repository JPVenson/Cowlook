using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Repositories;

/// <summary>Pictures belong to the person and not to one signature, because a text can be copied from one to another. The clean-up removes what no text shows.</summary>
public interface ISignaturePictureRepository
{
    Task<IReadOnlySet<Guid>> ListAsync(PrincipalScope scope, CancellationToken cancellationToken);

    Task<SignaturePictureDto?> FindAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken);

    Task AddAsync(PrincipalScope scope, SignaturePictureDto picture, CancellationToken cancellationToken);
}
