using Cowlook.Contracts;
using Cowlook.Core.Configuration;
using Cowlook.Core.Identifiers;

namespace Cowlook.Server.Services.Mail;

internal sealed class RemoteImageService(RemoteImageAddress addresses, RemoteImageClient client, ContentOptions content) : IRemoteImageService
{
    private const int LongestAddress = 4096;

    public IReadOnlyList<string?> Show(PrincipalScope scope, IReadOnlyList<string> targets) => [.. targets.Select(target =>
        content.RemoteContentEnabled && target.Length <= LongestAddress && Uri.TryCreate(target, UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp) && uri.UserInfo.Length == 0
            ? $"/{Routes.ApiPrefix}/images/remote/{addresses.Protect(scope, uri.AbsoluteUri)}" : null)];

    public async Task<byte[]?> FetchAsync(PrincipalScope scope, string token, CancellationToken cancellationToken) =>
        addresses.TryRead(scope, token) is { } target ? (await client.FetchAsync(scope.PrincipalId, target, cancellationToken))?.Content : null;
}
