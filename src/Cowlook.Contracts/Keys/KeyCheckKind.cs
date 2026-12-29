namespace Cowlook.Contracts;

/// <param name="Kind"><c>smime</c> or <c>openpgp</c>.</param>
/// <param name="SigningKeyId">The key of the sender that would sign, or null if none can.</param>
/// <param name="IsUnlocked">Whether it could sign now.</param>
/// <param name="CanEncrypt">The sender could read the message as well. Without that nothing is encrypted.</param>
/// <param name="Missing">Recipients without a usable key of this kind.</param>
/// <param name="Unconfirmed">Recipients whose key nobody vouches for.</param>
public sealed record KeyCheckKind(string Kind, Guid? SigningKeyId, bool IsUnlocked, bool CanEncrypt, IReadOnlyList<string> Missing, IReadOnlyList<string> Unconfirmed);
