using Cowlook.Core.Identifiers;

namespace Cowlook.Server.Services.Mail;

public interface IRemoteImageService
{
    /// <summary>For a text somebody writes. Whoever puts a picture there wants to see it.</summary>
    /// <returns>For each address where cowlook shows its picture, or null if it does not.</returns>
    IReadOnlyList<string?> Show(PrincipalScope scope, IReadOnlyList<string> targets);

    /// <returns>The picture behind an address that cowlook has put into a message, or null.</returns>
    Task<byte[]?> FetchAsync(PrincipalScope scope, string token, CancellationToken cancellationToken);
}
