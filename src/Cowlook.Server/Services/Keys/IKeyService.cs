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

    Task<KeyList> ConfirmAsync(PrincipalScope scope, Guid id, bool isConfirmed, CancellationToken cancellationToken);

    Task<KeyList> DeleteAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken);

    /// <summary>The whole key under its passphrase, which has to be entered once more.</summary>
    Task<KeyFile> ExportAsync(PrincipalScope scope, Guid id, string passphrase, CancellationToken cancellationToken);

    /// <summary>The keys that can help with a message.</summary>
    Task<KeyRing> OpenRingAsync(PrincipalScope scope, CancellationToken cancellationToken);
}
