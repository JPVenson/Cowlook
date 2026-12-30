using Cowlook.Contracts;
using Cowlook.Core.Cryptography;
using Cowlook.Core.Identifiers;

namespace Cowlook.Server.Services.Keys;

/// <summary>Keys for signed and encrypted mail. A passphrase the server does not keep protects the secret half of the own ones.</summary>
public interface IKeyService
{
    Task<KeyList> ListAsync(PrincipalScope scope, CancellationToken cancellationToken);

    Task<KeyList> ImportAsync(PrincipalScope scope, KeyImportRequest request, CancellationToken cancellationToken);

    Task<KeyList> CreateAsync(PrincipalScope scope, KeyCreateRequest request, CancellationToken cancellationToken);

    Task<KeyList> UnlockAsync(PrincipalScope scope, Guid id, string passphrase, CancellationToken cancellationToken);

    Task<KeyList> LockAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken);

    /// <exception cref="Core.Errors.ResourceNotFoundException">There is no such key, or it can be published under no address of the person.</exception>
    Task<KeyList> UpdateAsync(PrincipalScope scope, Guid id, KeyPatch patch, CancellationToken cancellationToken);

    Task<KeyList> DeleteAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken);

    /// <summary>The whole key under its passphrase, which has to be entered once more.</summary>
    Task<KeyFile> ExportAsync(PrincipalScope scope, Guid id, string passphrase, CancellationToken cancellationToken);

    /// <summary>The public half of a key, to be given to anybody.</summary>
    Task<KeyFile> ExportPublicAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken);

    /// <summary>Adds public keys of other people that were found somewhere.</summary>
    Task<KeyList> AddOthersAsync(PrincipalScope scope, IReadOnlyList<KeyDescription> found, CancellationToken cancellationToken);

    /// <summary>Whether a message could be signed and encrypted.</summary>
    Task<KeyCheck> CheckAsync(PrincipalScope scope, KeyCheckRequest request, CancellationToken cancellationToken);

    /// <summary>The keys that can help with a message.</summary>
    Task<KeyRing> OpenRingAsync(PrincipalScope scope, CancellationToken cancellationToken);
}
