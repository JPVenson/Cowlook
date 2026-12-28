using System.Net;
using System.Net.Sockets;
using Cowlook.Core.Rendering;

namespace Cowlook.Server.Services.Mail;

/// <summary>
/// Speaks to addresses that strangers wrote into their mail (D-47): fetches pictures, and leaves mailing lists. It speaks only to the public Internet: the
/// address is checked after the name was resolved and before the connection is made, also for every redirect.
/// </summary>
internal sealed class RemoteImageClient : IDisposable
{
    private const int MaxSize = 10 * 1024 * 1024;
    private const int MaxRedirects = 3;

    /// <summary>For everybody together. A picture is held in memory as a whole, so this also limits the memory.</summary>
    private const int MaxConcurrent = 32;

    private static readonly TimeSpan UsualTimeLimit = TimeSpan.FromSeconds(10);

    private readonly HttpClient _http;
    private readonly SemaphoreSlim _slots = new(MaxConcurrent);
    private readonly TimeSpan _timeLimit;

    private readonly HashSet<string> _deniedHosts;
    private readonly bool _allowsAnyPort;

    /// <param name="deniedHosts">cowlook's own servers, which have clients of their own.</param>
    /// <param name="deniedNetworks">Further networks the operator has named.</param>
    /// <param name="isAllowed">For tests: which addresses may be reached instead of the public ones.</param>
    /// <param name="timeLimit">For tests: how long everything may take, redirects included.</param>
    public RemoteImageClient(
        IEnumerable<string> deniedHosts, IReadOnlyList<IPNetwork> deniedNetworks, Func<IPAddress, bool>? isAllowed = null, TimeSpan? timeLimit = null)
    {
        _timeLimit = timeLimit ?? UsualTimeLimit;
        _deniedHosts = new(deniedHosts, StringComparer.OrdinalIgnoreCase);
        _allowsAnyPort = isAllowed is not null;
        bool Check(IPAddress address) => (isAllowed ?? IsPublic)(address) && !deniedNetworks.Any(network => network.Contains(address));
        _http = new(new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            UseProxy = false,
            AutomaticDecompression = DecompressionMethods.All,
            ConnectTimeout = TimeSpan.FromSeconds(5),
            MaxConnectionsPerServer = 8,
            ConnectCallback = async (context, cancellationToken) =>
            {
                var addresses = await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host, cancellationToken);
                if (addresses.Length == 0 || !addresses.All(Check))
                {
                    throw new HttpRequestException("This address is not on the public Internet.");
                }

                var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
                try
                {
                    await socket.ConnectAsync(addresses, context.DnsEndPoint.Port, cancellationToken);
                    return new NetworkStream(socket, ownsSocket: true);
                }
                catch
                {
                    socket.Dispose();
                    throw;
                }
            }
        })
        {
            Timeout = Timeout.InfiniteTimeSpan, MaxResponseContentBufferSize = MaxSize
        };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0");
        _http.DefaultRequestHeaders.Accept.ParseAdd("image/*");
    }

    /// <returns>The picture with the type its bytes show, or null if there is none.</returns>
    public async Task<(byte[] Content, string MediaType)?> FetchAsync(Uri target, CancellationToken cancellationToken)
    {
        // One limit for the whole way, so that a chain of slow redirects does not get it several times.
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        await _slots.WaitAsync(cancellationToken);
        try
        {
            limit.CancelAfter(_timeLimit);
            for (var step = 0; step <= MaxRedirects; step++)
            {
                if (target.Scheme is not ("http" or "https") || !(target.IsDefaultPort || _allowsAnyPort) || target.UserInfo.Length != 0

                    // With a dot at the end it is the same host.
                    || _deniedHosts.Contains(target.IdnHost.TrimEnd('.')))
                {
                    return null;
                }

                using var response = await _http.GetAsync(target, limit.Token);
                if ((int)response.StatusCode is >= 300 and < 400 && response.Headers.Location is { } location)
                {
                    var next = new Uri(target, location);
                    if (target.Scheme == "https" && next.Scheme != "https")
                    {
                        return null;
                    }

                    target = next;
                    continue;
                }

                if (!response.IsSuccessStatusCode)
                {
                    return null;
                }

                var content = await response.Content.ReadAsByteArrayAsync(limit.Token);
                return RasterImage.Detect(content.AsSpan(0, Math.Min(content.Length, RasterImage.SignatureLength))) is { } type ? (content, type) : null;
            }

            return null;
        }
        catch (Exception exception) when (exception is HttpRequestException or SocketException or IOException
            || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return null;
        }
        finally
        {
            _slots.Release();
        }
    }

    /// <summary>
    /// Asks a stranger's server to end a subscription (RFC 8058). It learns nothing it has not written into the message itself,
    /// and a redirect is not followed, because the request belongs to exactly this address.
    /// </summary>
    public async Task<bool> UnsubscribeAsync(Uri target, CancellationToken cancellationToken)
    {
        if (target.Scheme != Uri.UriSchemeHttps && !_allowsAnyPort || !(target.IsDefaultPort || _allowsAnyPort) || target.UserInfo.Length != 0
            || _deniedHosts.Contains(target.IdnHost.TrimEnd('.')))
        {
            return false;
        }

        try
        {
            using var body = new FormUrlEncodedContent([new("List-Unsubscribe", "One-Click")]);
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            limit.CancelAfter(_timeLimit);
            using var response = await _http.PostAsync(target, body, limit.Token);
            return response.IsSuccessStatusCode;
        }
        catch (Exception exception) when (exception is HttpRequestException or SocketException or IOException
            || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return false;
        }
    }

    public void Dispose()
    {
        _http.Dispose();
        _slots.Dispose();
    }

    /// <summary>Everything that is not reserved for private networks, the machine itself, groups or documentation.</summary>
    internal static bool IsPublic(IPAddress address)
    {
        address = address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
        return !Reserved.Any(network => network.BaseAddress.AddressFamily == address.AddressFamily && network.Contains(address))
            && (address.AddressFamily == AddressFamily.InterNetwork || IPNetwork.Parse("2000::/3").Contains(address));
    }

    private static readonly IPNetwork[] Reserved =
    [
        .. new[]
        {
            "0.0.0.0/8", "10.0.0.0/8", "100.64.0.0/10", "127.0.0.0/8", "169.254.0.0/16", "172.16.0.0/12", "192.0.0.0/24", "192.0.2.0/24", "192.88.99.0/24",
            "192.168.0.0/16", "198.18.0.0/15", "198.51.100.0/24", "203.0.113.0/24", "224.0.0.0/3",
            "2001::/23", "2001:db8::/32", "2002::/16", "3fff::/20"
        }.Select(IPNetwork.Parse)
    ];
}
