using System.Net;
using System.Net.Sockets;
using System.Threading.RateLimiting;
using Cowlook.Core.Identifiers;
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

    /// <summary>For one person, so that a newsletter with hundreds of pictures does not keep those of everybody else waiting.</summary>
    private const int MaxConcurrentForOne = 8;

    private static readonly TimeSpan UsualTimeLimit = TimeSpan.FromSeconds(10);

    private readonly HttpClient _http;
    private readonly SemaphoreSlim _slots = new(MaxConcurrent);
    private readonly PartitionedRateLimiter<PrincipalId> _shares = PartitionedRateLimiter.Create<PrincipalId, PrincipalId>(person =>
        RateLimitPartition.GetConcurrencyLimiter(person, _ => new() { PermitLimit = MaxConcurrentForOne, QueueLimit = int.MaxValue }));
    private readonly TimeSpan _timeLimit;

    private readonly OutboundGuard _guard;
    private readonly bool _allowsAnyPort;

    /// <param name="deniedHosts">cowlook's own servers, which have clients of their own.</param>
    /// <param name="deniedNetworks">Further networks the operator has named.</param>
    /// <param name="isAllowed">For tests: which addresses may be reached instead of the public ones.</param>
    /// <param name="timeLimit">For tests: how long everything may take, redirects included.</param>
    public RemoteImageClient(
        IEnumerable<string> deniedHosts, IReadOnlyList<IPNetwork> deniedNetworks, Func<IPAddress, bool>? isAllowed = null, TimeSpan? timeLimit = null)
    {
        _timeLimit = timeLimit ?? UsualTimeLimit;
        _guard = new(deniedHosts, deniedNetworks, isAllowed);
        _allowsAnyPort = isAllowed is not null;
        _http = new(new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            UseProxy = false,
            AutomaticDecompression = DecompressionMethods.All,
            ConnectTimeout = TimeSpan.FromSeconds(5),
            MaxConnectionsPerServer = 8,
            ConnectCallback = _guard.ConnectAsync
        })
        {
            Timeout = Timeout.InfiniteTimeSpan, MaxResponseContentBufferSize = MaxSize
        };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0");
        _http.DefaultRequestHeaders.Accept.ParseAdd("image/*");
    }

    /// <returns>The picture with the type its bytes show, or null if there is none.</returns>
    public async Task<(byte[] Content, string MediaType)?> FetchAsync(PrincipalId person, Uri target, CancellationToken cancellationToken)
    {
        // One limit for the whole way, so that a chain of slow redirects does not get it several times.
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        using var share = await _shares.AcquireAsync(person, 1, cancellationToken);
        await _slots.WaitAsync(cancellationToken);
        try
        {
            limit.CancelAfter(_timeLimit);
            for (var step = 0; step <= MaxRedirects; step++)
            {
                if (target.Scheme is not ("http" or "https") || !(target.IsDefaultPort || _allowsAnyPort) || target.UserInfo.Length != 0 || _guard.IsDenied(target))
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
            || _guard.IsDenied(target))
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
        _shares.Dispose();
    }
}
