using Cowlook.Core.Identifiers;

namespace Cowlook.Server.Services.Mail;

internal sealed class RemoteImageService(RemoteImageAddress addresses, RemoteImageClient client) : IRemoteImageService
{
    public async Task<byte[]?> FetchAsync(PrincipalScope scope, string token, CancellationToken cancellationToken) =>
        addresses.TryRead(scope, token) is { } target ? (await client.FetchAsync(scope.PrincipalId, target, cancellationToken))?.Content : null;
}
