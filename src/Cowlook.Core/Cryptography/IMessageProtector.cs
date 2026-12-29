namespace Cowlook.Core.Cryptography;

/// <summary>Opens and closes whole messages. Streams have to be seekable and are left open.</summary>
public interface IMessageProtector
{
    /// <summary>
    /// Checks signatures and decrypts. Only what protects the message as a whole counts: an encrypted part beside a readable one is left as
    /// it is, because the two together could give away the secret one.
    /// </summary>
    /// <param name="readable">Gets the message with its header and the decrypted content.</param>
    Task<OpenedMessage> OpenAsync(Stream message, KeyRing keys, Stream readable, CancellationToken cancellationToken);

    /// <summary>Signs, encrypts, or both. The header stays as it is.</summary>
    /// <exception cref="KeyException">A key cannot be used for this.</exception>
    Task SealAsync(Stream message, SealOptions options, Stream target, CancellationToken cancellationToken);
}
