using System.Net;
using Cowlook.Core.Providers;

namespace Cowlook.Server.Services.Groupware;

/// <summary>Fetches calendars from addresses that people have entered (D-47). It never sends a credential.</summary>
internal sealed class CalendarFeedClient : IDisposable
{
    private const int MaxSize = 10 * 1024 * 1024;
    private const int MaxRedirects = 5;

    /// <summary>For everybody together. A calendar is held in memory as a whole.</summary>
    private const int MaxConcurrent = 8;

    private static readonly TimeSpan TimeLimit = TimeSpan.FromSeconds(20);

    private readonly HttpClient _http;
    private readonly SemaphoreSlim _slots = new(MaxConcurrent);

    public CalendarFeedClient(OutboundGuard guard)
    {
        _http = new(new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            UseProxy = false,
            AutomaticDecompression = DecompressionMethods.All,
            ConnectTimeout = TimeSpan.FromSeconds(10),
            ConnectCallback = guard.ConnectAsync
        })
        {
            Timeout = Timeout.InfiniteTimeSpan, MaxResponseContentBufferSize = MaxSize
        };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("cowlook-calendar/1");
        _http.DefaultRequestHeaders.Accept.ParseAdd("text/calendar, */*;q=0.5");
    }

    /// <param name="knownVersion">What the last answer said about its version.</param>
    /// <returns>Null if nothing has changed since then.</returns>
    /// <exception cref="ProviderException">There is no usable answer.</exception>
    public async Task<(byte[] Content, string? Version)?> FetchAsync(Uri address, string? knownVersion, CancellationToken cancellationToken)
    {
        // One limit for the whole way, so that a chain of slow redirects does not get it several times.
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        await _slots.WaitAsync(cancellationToken);
        try
        {
            limit.CancelAfter(TimeLimit);
            for (var step = 0; step <= MaxRedirects; step++)
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, address);
                if (knownVersion is not null)
                {
                    request.Headers.TryAddWithoutValidation("If-None-Match", knownVersion);
                }

                using var response = await _http.SendAsync(request, limit.Token);
                switch (response.StatusCode)
                {
                    case HttpStatusCode.NotModified:
                        return null;
                    case >= HttpStatusCode.Ambiguous and < HttpStatusCode.BadRequest when response.Headers.Location is { } location:
                        address = Follow(address, new(address, location));
                        continue;
                    case HttpStatusCode.OK:
                        return (await response.Content.ReadAsByteArrayAsync(limit.Token), response.Headers.ETag?.ToString());
                    default:
                        throw new ProviderException(KindOf(response.StatusCode), $"HTTP {(int)response.StatusCode}", response.Headers.RetryAfter?.Delta);
                }
            }

            throw new ProviderException(ProviderErrorKind.Rejected, "The address redirects too often.");
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new ProviderException(ProviderErrorKind.Timeout, innerException: exception);
        }
        catch (HttpRequestException exception)
        {
            throw new ProviderException(exception.HttpRequestError switch
            {
                HttpRequestError.ConfigurationLimitExceeded => ProviderErrorKind.LimitExceeded,
                HttpRequestError.SecureConnectionError => ProviderErrorKind.TlsFailure,
                _ => ProviderErrorKind.Unreachable
            }, innerException: exception);
        }
        catch (IOException exception)
        {
            throw new ProviderException(ProviderErrorKind.ConnectionLost, innerException: exception);
        }
        finally
        {
            _slots.Release();
        }
    }

    public void Dispose()
    {
        _http.Dispose();
        _slots.Dispose();
    }

    /// <summary>Where a redirect leads passes the same rules as what a person enters. Where it connects to is checked by the guard.</summary>
    private static Uri Follow(Uri from, Uri to) =>
        (to.Scheme == Uri.UriSchemeHttps || (to.Scheme == Uri.UriSchemeHttp && from.Scheme == Uri.UriSchemeHttp)) && to.UserInfo.Length == 0
            ? to
            : throw new ProviderException(ProviderErrorKind.Rejected, "The address redirects to where it must not.");

    private static ProviderErrorKind KindOf(HttpStatusCode status) => status switch
    {
        HttpStatusCode.Unauthorized => ProviderErrorKind.AuthenticationFailed,
        HttpStatusCode.Forbidden => ProviderErrorKind.PermissionDenied,
        HttpStatusCode.NotFound or HttpStatusCode.Gone => ProviderErrorKind.NotFound,
        HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable => ProviderErrorKind.Throttled,
        >= HttpStatusCode.InternalServerError => ProviderErrorKind.Transient,
        _ => ProviderErrorKind.Rejected
    };
}
