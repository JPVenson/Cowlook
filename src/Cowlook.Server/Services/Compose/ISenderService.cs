using Cowlook.Contracts;
using Cowlook.Core.Identifiers;
using Cowlook.Server.Services.Mail;

namespace Cowlook.Server.Services.Compose;

/// <summary>From which addresses somebody writes (architecture/07, sections 3 to 6).</summary>
public interface ISenderService
{
    Task<SenderOptions> GetOptionsAsync(PrincipalScope scope, CancellationToken cancellationToken);

    /// <summary>Finds out whether the mailbox may send as an address, by asking the mail server if nothing else tells.</summary>
    /// <param name="canAsk">False where nobody can wait for the mail server.</param>
    Task<SenderVerdict> CheckAsync(PrincipalScope scope, Guid accountId, string address, bool canAsk, CancellationToken cancellationToken, bool isAgain = false);

    Task<SenderOptions> PutIdentityAsync(PrincipalScope scope, IdentityRequest request, CancellationToken cancellationToken);

    Task<SenderOptions> DeleteIdentityAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken);

    Task<SenderOptions> PutSignatureAsync(PrincipalScope scope, SignatureRequest request, CancellationToken cancellationToken);

    Task<SenderOptions> DeleteSignatureAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken);

    /// <summary>Stores a picture for a signature or a template. Without one that shows it, it goes again.</summary>
    Task<DraftAttachment> AddPictureAsync(PrincipalScope scope, string name, Stream content, CancellationToken cancellationToken);

    Task<MessageFile> OpenPictureAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken);
}
