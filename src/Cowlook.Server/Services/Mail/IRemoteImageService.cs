using Cowlook.Core.Identifiers;

namespace Cowlook.Server.Services.Mail;

public interface IRemoteImageService
{
    /// <returns>The picture behind an address that cowlook has put into a message, or null.</returns>
    Task<byte[]?> FetchAsync(PrincipalScope scope, string token, CancellationToken cancellationToken);
}
