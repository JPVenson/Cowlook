using Cowlook.Contracts;

namespace Cowlook.Client.Core.Repositories;

/// <summary>From whom somebody writes, and to whom.</summary>
public interface ISenderRepository
{
    Task<SenderOptions> GetAsync(CancellationToken cancellationToken);

    Task<SenderVerdict> CheckAsync(Guid accountId, string address, bool isAgain, CancellationToken cancellationToken);

    Task<SenderOptions> PutIdentityAsync(IdentityRequest identity, CancellationToken cancellationToken);

    Task<SenderOptions> DeleteIdentityAsync(Guid id, CancellationToken cancellationToken);

    Task<SenderOptions> PutSignatureAsync(SignatureRequest signature, CancellationToken cancellationToken);

    Task<SenderOptions> DeleteSignatureAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<MailAddress>> FindPeopleAsync(string text, CancellationToken cancellationToken);

    Task ForgetPersonAsync(string address, CancellationToken cancellationToken);
}
