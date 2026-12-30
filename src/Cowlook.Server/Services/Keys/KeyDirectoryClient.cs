using System.Net;
using System.Net.Sockets;

namespace Cowlook.Server.Services.Keys;

/// <summary>
/// Asks the domain of an address for its key (OpenPGP Web Key Directory, draft-koch-openpgp-webkey-service). It asks only when somebody
/// wants it, over TLS, and reaches the public Internet only, because the domain can be chosen by anybody.
/// </summary>
internal sealed class KeyDirectoryClient : IDisposable
{
    private const int MaxSize = 256 * 1024;

    private static readonly TimeSpan TimeLimit = TimeSpan.FromSeconds(10);
    private readonly HttpClient _http;
    private readonly OutboundGuard _guard;
    private readonly Uri? _instead;

    /// <param name="deniedHosts">cowlook's own servers.</param>
    /// <param name="deniedNetworks">Further networks the operator has named.</param>
    /// <param name="instead">For tests: the server that is asked instead of every domain.</param>
    public KeyDirectoryClient(IEnumerable<string> deniedHosts, IReadOnlyList<IPNetwork> deniedNetworks, Uri? instead = null)
    {
        _instead = instead;
        _guard = new(deniedHosts, deniedNetworks, instead is null ? null : _ => true);
        _http = new(new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false, UseProxy = false, ConnectTimeout = TimeSpan.FromSeconds(5), ConnectCallback = _guard.ConnectAsync })
        {
            Timeout = Timeout.InfiniteTimeSpan, MaxResponseContentBufferSize = MaxSize
        };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0");
    }

    /// <returns>What the directory has for the address, or null.</returns>
    public async Task<byte[]?> FindAsync(string address, CancellationToken cancellationToken)
    {
        foreach (var target in AddressesOf(address))
        {
            if (await FetchAsync(target, cancellationToken) is { Length: > 0 } found)
            {
                return found;
            }
        }

        return null;
    }

    /// <summary>First the server that is only for keys, then the web server of the domain.</summary>
    internal static IReadOnlyList<Uri> AddressesOf(string address)
    {
        var (domain, hash) = KeyDirectoryName.Of(address);
        var name = $"{hash}?l={Uri.EscapeDataString(address[..address.LastIndexOf('@')])}";
        return [new($"https://openpgpkey.{domain}/.well-known/openpgpkey/{domain}/hu/{name}"), new($"https://{domain}/.well-known/openpgpkey/hu/{name}")];
    }

    public void Dispose() => _http.Dispose();


    private async Task<byte[]?> FetchAsync(Uri target, CancellationToken cancellationToken)
    {
        if (_guard.IsDenied(target))
        {
            return null;
        }

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(TimeLimit);
        try
        {
            using var response = await _http.GetAsync(_instead is null ? target : new Uri(_instead, target.PathAndQuery), limit.Token);
            return response.StatusCode == HttpStatusCode.OK ? await response.Content.ReadAsByteArrayAsync(limit.Token) : null;
        }
        catch (Exception exception) when (exception is HttpRequestException or SocketException or IOException || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return null;
        }
    }
}
