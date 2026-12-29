using System.Net;

namespace Cowlook.Server.Services.Notices;

/// <summary>Hands notices to the push services of the makers of browsers, and to nobody else, because a browser names the address.</summary>
internal sealed class PushClient : IDisposable
{
    private static readonly TimeSpan TimeLimit = TimeSpan.FromSeconds(15);

    /// <summary>Chrome and its relatives, Firefox, Safari, Edge. With a dot in front everything below that name counts as well.</summary>
    private static readonly string[] Services = ["fcm.googleapis.com", ".push.services.mozilla.com", ".push.apple.com", ".notify.windows.com"];

    private readonly HttpClient _http;
    private readonly Uri? _instead;
    private readonly PushKey _key;

    /// <param name="deniedNetworks">Networks the operator has named besides the private ones.</param>
    /// <param name="instead">For tests: the server that gets everything.</param>
    public PushClient(PushKey key, IReadOnlyList<IPNetwork> deniedNetworks, Uri? instead = null)
    {
        (_key, _instead) = (key, instead);
        var guard = new OutboundGuard([], deniedNetworks, instead is null ? null : _ => true);
        _http = new(new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false, UseProxy = false, ConnectTimeout = TimeSpan.FromSeconds(10), ConnectCallback = guard.ConnectAsync })
        {
            Timeout = TimeLimit
        };
    }

    public static bool IsKnown(string endpoint) => Uri.TryCreate(endpoint, UriKind.Absolute, out var address) && address is { Scheme: "https", IsDefaultPort: true, UserInfo: "" }
        && Services.Any(service => service[0] == '.' ? address.Host.EndsWith(service, StringComparison.OrdinalIgnoreCase) : address.Host.Equals(service, StringComparison.OrdinalIgnoreCase));

    /// <param name="content">Encrypted for the browser.</param>
    /// <param name="keepFor">How long the service tries. After that the notice would be of no use.</param>
    public async Task<PushOutcome> SendAsync(string endpoint, byte[] content, TimeSpan keepFor, CancellationToken cancellationToken)
    {
        var address = new Uri(endpoint);
        using var request = new HttpRequestMessage(HttpMethod.Post, _instead is null ? address : new Uri(_instead, address.PathAndQuery)) { Content = new ByteArrayContent(content) };
        request.Content.Headers.ContentEncoding.Add("aes128gcm");
        request.Content.Headers.ContentType = new("application/octet-stream");
        request.Headers.TryAddWithoutValidation("Authorization", _key.Sign(address));
        request.Headers.Add("TTL", ((int)keepFor.TotalSeconds).ToString(System.Globalization.CultureInfo.InvariantCulture));
        request.Headers.Add("Urgency", "high");
        try
        {
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            return response.StatusCode switch
            {
                HttpStatusCode.NotFound or HttpStatusCode.Gone or HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized => PushOutcome.Gone,
                _ => response.IsSuccessStatusCode ? PushOutcome.Taken : PushOutcome.Failed
            };
        }
        catch (Exception exception) when (exception is HttpRequestException || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return PushOutcome.Failed;
        }
    }

    public void Dispose() => _http.Dispose();
}
