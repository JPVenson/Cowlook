using Cowlook.Contracts;
using Cowlook.Core.Cryptography;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;

namespace Cowlook.Server.Services.Mail;

/// <summary>What is inside of a message. It is fetched from the mail server when somebody opens it.</summary>
/// <exception cref="ResourceNotFoundException">The message does not exist or belongs to somebody else.</exception>
public interface IMessageContentService
{
    /// <param name="showRemote">Show pictures from the Internet this time.</param>
    /// <param name="asText">Show the text only, whatever the sender chose.</param>
    Task<MessageBody> GetBodyAsync(PrincipalScope scope, Guid id, bool showRemote, bool asText, CancellationToken cancellationToken);

    /// <summary>Tells the sender of a newsletter that the person does not want it any more.</summary>
    /// <exception cref="RequestRefusedException">The message does not offer it.</exception>
    /// <exception cref="BackEndRefusedException">The sender's server did not take it.</exception>
    Task<MessageHeaders> GetHeadersAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken);

    /// <summary>The beginning of a text file.</summary>
    /// <exception cref="RequestRefusedException">It is no text.</exception>
    Task<AttachmentText> GetTextAsync(PrincipalScope scope, Guid id, string partId, CancellationToken cancellationToken);

    /// <summary>Opens a message that is attached to another one. No sender in it is trusted, because anybody can write a header.</summary>
    /// <exception cref="Core.Errors.ResourceNotFoundException">The part is none.</exception>
    Task<AttachedMessage> GetAttachedAsync(PrincipalScope scope, Guid id, string partId, bool showRemote, CancellationToken cancellationToken);

    Task UnsubscribeAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken);

    /// <summary>The message as it is stored. The caller closes the stream.</summary>
    Task<MessageFile> OpenRawAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken);

    /// <summary>The message as it can be read: decrypted if it was encrypted and the key is unlocked in this session.</summary>
    /// <returns>Its subject is the one the sender has protected, or null if everybody could see the same one.</returns>
    Task<(Stream Content, EncryptionState Encryption, string? Subject)> OpenReadableAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken);

    /// <summary>The keys a message brings along for its sender.</summary>
    Task<IReadOnlyList<KeyDescription>> FindKeysAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken);

    /// <summary>One attachment or inline picture, decoded.</summary>
    Task<MessageFile> OpenPartAsync(PrincipalScope scope, Guid id, string partId, CancellationToken cancellationToken);

    /// <summary>All attachments in one archive.</summary>
    Task<MessageFile> OpenArchiveAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken);
}
