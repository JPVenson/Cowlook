namespace Cowlook.Core.Cryptography;

/// <summary>How a message is protected before it leaves.</summary>
/// <param name="Kind">One of <see cref="KeyKinds"/>.</param>
/// <param name="Signer">The own key that signs, unlocked. Null for a message without a signature.</param>
/// <param name="Recipients">Public keys the message is encrypted for, the own one included. Empty for a message everybody can read.</param>
/// <param name="HidesSubject">Only the recipients see the subject. Has no meaning without them.</param>
/// <param name="Autocrypt">Value of the header with which the recipients learn the key of the sender, or null.</param>
public sealed record SealOptions(string Kind, OwnKey? Signer, IReadOnlyList<ReadOnlyMemory<byte>> Recipients, string? Autocrypt = null, bool HidesSubject = false);
