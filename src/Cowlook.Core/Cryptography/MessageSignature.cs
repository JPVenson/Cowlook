namespace Cowlook.Core.Cryptography;

/// <param name="Signer">Null if the key is not known.</param>
/// <param name="KeyId">Of the OpenPGP key that signed, to look for it.</param>
/// <param name="IsTrusted">An authority that this server trusts has issued the certificate for mail. Always false for OpenPGP.</param>
/// <param name="SignedAt">As the signer says.</param>
public sealed record MessageSignature(SignatureState State, string Kind, KeyDescription? Signer, string? KeyId, bool IsTrusted, DateTimeOffset? SignedAt);
