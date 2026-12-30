using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Repositories;

/// <summary>Keys for signed and encrypted mail: the own ones, and the public halves of other people's.</summary>
public interface IKeyRepository
{
    Task<IReadOnlyList<StoredKeyDto>> ListAsync(PrincipalScope scope, CancellationToken cancellationToken);

    /// <summary>Finds an OpenPGP key by the short id of one of its parts.</summary>
    Task<StoredKeyDto?> FindByKeyIdAsync(PrincipalScope scope, long keyId, CancellationToken cancellationToken);

    /// <summary>Adds a key, or replaces the one with the same fingerprint.</summary>
    Task PutAsync(PrincipalScope scope, StoredKeyDto key, CancellationToken cancellationToken);

    Task DeleteAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken);

    /// <summary>What anybody may find under a name of the key directory. Whoever asks is not signed in.</summary>
    /// <param name="backEndId">The own mail server. Only its mailboxes say who somebody is.</param>
    /// <returns>The latest first.</returns>
    Task<IReadOnlyList<PublishedKeyDto>> ListPublishedAsync(string name, string backEndId, CancellationToken cancellationToken);
}
