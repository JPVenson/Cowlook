namespace Cowlook.Contracts;

/// <param name="Verdict">
/// <c>confirmed</c>: unchanged, and the key belongs to the sender. <c>unconfirmed</c>: unchanged, but nobody vouches for the key.
/// <c>otherAddress</c>: unchanged, but signed by somebody else than the sender. <c>altered</c>, <c>unknownKey</c>, <c>expired</c>, <c>unreadable</c>.
/// </param>
/// <param name="Name">As the key says.</param>
/// <param name="Fingerprint">Of the key, or its short id if the key is not known.</param>
/// <param name="SignedAt">As the signer says.</param>
public sealed record SignatureNotice(string Verdict, string? Name, string? Address, string? Issuer, string? Fingerprint, DateTimeOffset? SignedAt);
