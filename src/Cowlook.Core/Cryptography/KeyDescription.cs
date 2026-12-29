namespace Cowlook.Core.Cryptography;

/// <summary>What a key says about itself.</summary>
/// <param name="Kind">One of <see cref="KeyKinds"/>.</param>
/// <param name="Fingerprint">Hexadecimal digits in upper case.</param>
/// <param name="Addresses">In lower case.</param>
/// <param name="Issuer">Who vouches for it. Null for a key that nobody else has signed.</param>
/// <param name="PublicData">The certificate with its chain, or the public keys, in the binary form of this kind.</param>
/// <param name="KeyIds">Short ids of an OpenPGP key and of those that belong to it. Empty for a certificate.</param>
public sealed record KeyDescription(
    string Kind, string Fingerprint, string Name, IReadOnlyList<string> Addresses, string Algorithm, string? Issuer,
    DateTimeOffset CreatedAt, DateTimeOffset? ExpiresAt, bool CanSign, bool CanEncrypt, ReadOnlyMemory<byte> PublicData, IReadOnlyList<long> KeyIds);
