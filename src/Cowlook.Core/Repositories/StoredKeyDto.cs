namespace Cowlook.Core.Repositories;

/// <summary>A key somebody has added.</summary>
/// <param name="Kind">One of <see cref="Cryptography.KeyKinds"/>.</param>
/// <param name="Addresses">In lower case.</param>
/// <param name="KeyIds">Short ids of an OpenPGP key and of those that belong to it. A signature names only one of them.</param>
/// <param name="ProtectedSecret">Encrypted with the passphrase of the person. Null for the key of somebody else.</param>
/// <param name="IsConfirmed">The person has compared the fingerprint.</param>
public sealed record StoredKeyDto(
    Guid Id, string Kind, string Fingerprint, string Name, IReadOnlyList<string> Addresses, string Algorithm, string? Issuer, DateTimeOffset CreatedAt, DateTimeOffset? ExpiresAt,
    byte[] PublicData, IReadOnlyList<long> KeyIds, byte[]? ProtectedSecret, bool IsConfirmed, DateTimeOffset AddedAt);
