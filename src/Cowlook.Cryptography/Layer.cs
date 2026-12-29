using Cowlook.Core.Cryptography;
using MimeKit;

namespace Cowlook.Cryptography;

/// <summary>What was under one layer of protection.</summary>
/// <param name="Content">Null if it could not be opened.</param>
internal sealed record Layer(EncryptionState Encryption, MimeEntity? Content, IReadOnlyList<MessageSignature> Signatures);
