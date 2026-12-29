namespace Cowlook.Core.Cryptography;

/// <summary>What was found in a message.</summary>
/// <param name="Kind">One of <see cref="KeyKinds"/>, or null for an ordinary message.</param>
/// <param name="HasNewContent">The readable message was written. Otherwise the original is what can be shown.</param>
/// <param name="KeyIds">Own keys that would open it and are locked.</param>
/// <param name="Subject">The real subject, if it was encrypted as well.</param>
public sealed record OpenedMessage(
    string? Kind, EncryptionState Encryption, IReadOnlyList<MessageSignature> Signatures, bool HasNewContent, IReadOnlyList<Guid> KeyIds, string? Subject = null)
{
    public static readonly OpenedMessage Ordinary = new(null, EncryptionState.None, [], false, []);
}
