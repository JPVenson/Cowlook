using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Security;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Cowlook.Core.Configuration;
using Cowlook.Core.Providers;
using Microsoft.Extensions.Logging;

namespace Cowlook.Providers.Dav.Protocol;

/// <summary>
/// Sends requests to the one configured server, for all accounts. It knows HTTP and nothing about calendars. It never sends
/// a credential to another host, follows redirects itself and limits how many requests run at a time.
/// </summary>
internal sealed partial class DavClient : IDisposable
{
    // One name that matches none of the patterns for which SOGo changes its answers.
    private const string UserAgent = "cowlook-dav/1";
    private const int MaxRedirects = 3;

    private readonly DavOptions _options;
    private readonly HttpMessageInvoker _pooled;
    private readonly Lazy<HttpMessageInvoker> _unpooled;
    private readonly SemaphoreSlim _gate;
    private readonly ILogger _logger;

    /// <summary>
    /// The server closes the connection after every answer, as HTTP/1.0 does. .NET keeps such a connection in its pool
    /// nevertheless and loses up to half of the requests that have a body. Then no connection is used twice.
    /// </summary>
    private volatile bool _closesConnections;

    public DavClient(DavOptions options, ILogger<DavClient> logger)
    {
        _options = options;
        _logger = logger;
        _gate = new(options.MaxConcurrentRequests);
        _pooled = new(CreateHandler(options, TimeSpan.FromMinutes(10)));
        _unpooled = new(() => new(CreateHandler(options, TimeSpan.Zero)));
    }

    public Uri BaseUrl => _options.BaseUrl;

    /// <summary>
    /// Sends one request. Whoever stops waiting does not stop the request: the server works on it anyway, so it keeps its
    /// place until the answer or the time limit.
    /// </summary>
    /// <returns>Any answer but a redirect. The caller decides which status is a failure.</returns>
    public async Task<DavResponse> SendAsync(DavRequest request, GroupwareCredential credential, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        var work = Task.Run(async () =>
        {
            try
            {
                return await SendAsync(request, credential);
            }
            finally
            {
                _gate.Release();
            }
        }, CancellationToken.None);
        return await work.WaitAsync(cancellationToken);
    }

    public void Dispose()
    {
        _pooled.Dispose();
        if (_unpooled.IsValueCreated)
        {
            _unpooled.Value.Dispose();
        }

        _gate.Dispose();
    }

    /// <summary>Connections that trust what the operator trusts and go nowhere else.</summary>
    public static SocketsHttpHandler CreateHandler(DavOptions options, TimeSpan connectionLifetime)
    {
        var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            UseProxy = false,
            AutomaticDecompression = DecompressionMethods.All,
            MaxConnectionsPerServer = options.MaxConcurrentRequests,
            PooledConnectionLifetime = connectionLifetime,
            PooledConnectionIdleTimeout = TimeSpan.FromSeconds(30),
            ConnectTimeout = options.Timeout,
            ConnectCallback = options.Connect
        };
        if (options.TrustedRoots is { } roots)
        {
            var policy = new X509ChainPolicy
            {
                TrustMode = X509ChainTrustMode.CustomRootTrust,
                RevocationMode = X509RevocationMode.NoCheck
            };
            policy.CustomTrustStore.AddRange(roots);
            handler.SslOptions = new SslClientAuthenticationOptions { CertificateChainPolicy = policy };
        }

        WebDetour.Apply(handler, options.Endpoint);
        return handler;
    }

    private async Task<DavResponse> SendAsync(DavRequest request, GroupwareCredential credential)
    {
        using var timeout = new CancellationTokenSource(_options.Timeout);
        var startedAt = Stopwatch.GetTimestamp();
        try
        {
            var address = new Uri(_options.BaseUrl, request.Path);
            for (var redirects = 0; ; redirects++)
            {
                using var message = CreateMessage(request, address, credential);
                using var answer = await (_closesConnections ? _unpooled.Value : _pooled).SendAsync(message, timeout.Token);
                if (answer.Version < HttpVersion.Version11 && !answer.Headers.Connection.Contains("keep-alive", StringComparer.OrdinalIgnoreCase))
                {
                    _closesConnections = true;
                }

                if (FindRedirect(request, address, answer) is not { } target)
                {
                    var response = await ReadAsync(answer, address.AbsolutePath, timeout.Token);
                    var elapsed = Stopwatch.GetElapsedTime(startedAt);
                    LogAnswer(request.Method, (int)response.Status, elapsed.TotalMilliseconds, response.Body.Length);
                    return response;
                }

                if (redirects == MaxRedirects)
                {
                    throw new ProviderException(ProviderErrorKind.ProtocolViolation, "The server redirects too often.");
                }

                address = target;
            }
        }
        catch (OperationCanceledException exception)
        {
            LogFailure(request.Method, ProviderErrorKind.Timeout);
            throw new ProviderException(ProviderErrorKind.Timeout, innerException: exception);
        }
        catch (HttpRequestException exception)
        {
            var failure = DavErrors.From(exception);
            LogFailure(request.Method, failure.Kind);
            throw failure;
        }
        catch (IOException exception)
        {
            LogFailure(request.Method, ProviderErrorKind.ConnectionLost);
            throw new ProviderException(ProviderErrorKind.ConnectionLost, innerException: exception);
        }
    }

    private static HttpRequestMessage CreateMessage(DavRequest request, Uri address, GroupwareCredential credential)
    {
        var message = new HttpRequestMessage(new HttpMethod(request.Method), address);
        message.Headers.Authorization = new AuthenticationHeaderValue("Basic",
            Convert.ToBase64String(Encoding.UTF8.GetBytes($"{credential.LoginName}:{credential.Password}")));
        message.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
        if (request.Depth is { } depth)
        {
            message.Headers.TryAddWithoutValidation("Depth", depth == 0 ? "0" : "1");
        }

        if (request.IfMatch is { } version)
        {
            message.Headers.TryAddWithoutValidation("If-Match", version);
        }

        if (request.Destination is { } destination)
        {
            message.Headers.TryAddWithoutValidation("Destination", new Uri(address, destination).AbsoluteUri);
            message.Headers.TryAddWithoutValidation("Overwrite", "F");
        }

        if (request.MustNotExist)
        {
            message.Headers.TryAddWithoutValidation("If-None-Match", "*");
        }

        if (request.Xml is not null || request.Text is not null)
        {
            message.Content = new ByteArrayContent(request.Xml is null ? Encoding.UTF8.GetBytes(request.Text!) : DavXml.Write(request.Xml));
            message.Content.Headers.TryAddWithoutValidation("Content-Type", request.ContentType ?? "application/xml; charset=utf-8");
        }

        return message;
    }

    /// <summary>
    /// Where the server wants the request to go. A change of the method is not accepted, so a write follows only a redirect
    /// that keeps it.
    /// </summary>
    private Uri? FindRedirect(DavRequest request, Uri address, HttpResponseMessage answer)
    {
        var isWrite = request.Method is not ("PROPFIND" or "REPORT" or "GET" or "OPTIONS");
        switch ((int)answer.StatusCode)
        {
            case 307 or 308:
            case 301 or 302 when !isWrite:
                break;
            case >= 300 and < 400:
                throw new ProviderException(ProviderErrorKind.ProtocolViolation, $"HTTP {(int)answer.StatusCode}");
            default:
                return null;
        }

        var location = answer.Headers.NonValidated.TryGetValues("Location", out var values) ? values.ToString() : "";
        if (!Uri.TryCreate(address, location, out var target) || !DavPath.IsSameOrigin(target, _options.BaseUrl) || target.UserInfo.Length != 0)
        {
            throw new ProviderException(ProviderErrorKind.Rejected, "The server redirects to another host. That is not followed.");
        }

        return target;
    }

    private async Task<DavResponse> ReadAsync(HttpResponseMessage answer, string path, CancellationToken cancellationToken)
    {
        string? Header(string name) => answer.Headers.NonValidated.TryGetValues(name, out var values) ? values.ToString() : null;
        var retryAfter = answer.Headers.RetryAfter;
        return new(answer.StatusCode, DavPath.Normalize(path, _options.BaseUrl) ?? path, await ReadBodyAsync(answer.Content, cancellationToken))
        {
            ETag = Header("ETag"),
            ServerTime = answer.Headers.Date,
            RetryAfter = retryAfter?.Delta ?? (retryAfter?.Date is { } date && answer.Headers.Date is { } now && date > now ? date - now : null),
            Compliance = SplitList(Header("DAV")),
            Methods = SplitList(answer.Content.Headers.NonValidated.TryGetValues("Allow", out var allow) ? allow.ToString() : null)
        };
    }

    private static string[] SplitList(string? text) =>
        (text ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    private async Task<byte[]> ReadBodyAsync(HttpContent content, CancellationToken cancellationToken)
    {
        await using var stream = await content.ReadAsStreamAsync(cancellationToken);
        using var body = new MemoryStream();
        var buffer = new byte[16 * 1024];
        while (await stream.ReadAsync(buffer, cancellationToken) is > 0 and var length)
        {
            if (body.Length + length > _options.MaxResponseBytes)
            {
                throw new ProviderException(ProviderErrorKind.LimitExceeded, "The answer of the server is too large.");
            }

            body.Write(buffer, 0, length);
        }

        return body.ToArray();
    }

    // Neither addresses nor bodies: both name people.
    [LoggerMessage(EventId = 4001, Level = LogLevel.Debug, Message = "DAV {Method} gave {Status} after {Milliseconds:0} ms with {Bytes} bytes.")]
    private partial void LogAnswer(string method, int status, double milliseconds, int bytes);

    [LoggerMessage(EventId = 4002, Level = LogLevel.Warning, Message = "DAV {Method} failed: {Kind}.")]
    private partial void LogFailure(string method, ProviderErrorKind kind);
}
