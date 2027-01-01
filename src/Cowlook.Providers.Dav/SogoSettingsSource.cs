using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Cowlook.Core.Providers;
using Cowlook.Core.Sogo;
using Cowlook.Providers.Dav.Protocol;

namespace Cowlook.Providers.Dav;

/// <summary>Reads one address beside the calendars, which exists where the operator has added it. Somebody does this once, so no connection is kept.</summary>
internal sealed class SogoSettingsSource(IReadOnlyDictionary<string, DavOptions> servers) : ISogoSettingsSource
{
    /// <summary>Known to the file for mailcow's web server, <c>deploy/compose/proxy/site.cowlook-sogo.custom</c>.</summary>
    private const string Address = "cowlook-settings";

    /// <summary>Pictures in signatures are part of them.</summary>
    private const int MaxBytes = 8 * 1024 * 1024;

    private static readonly TimeSpan TimeLimit = TimeSpan.FromSeconds(10);

    public async Task<SogoSettings?> FindAsync(string backEndId, GroupwareCredential credential, CancellationToken cancellationToken)
    {
        if (servers.GetValueOrDefault(backEndId) is not { Dialect: DavDialect.Sogo } options)
        {
            return null;
        }

        using var http = new HttpClient(DavClient.CreateHandler(options, connectionLifetime: TimeSpan.Zero)) { Timeout = TimeLimit, MaxResponseContentBufferSize = MaxBytes };
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(options.BaseUrl, Address));
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{credential.LoginName}:{credential.Password}")));
        try
        {
            using var response = await http.SendAsync(request, cancellationToken);
            return response.StatusCode == HttpStatusCode.OK ? SogoSettingsReader.Read(JsonElement.Parse(await response.Content.ReadAsByteArrayAsync(cancellationToken))) : null;
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            // Without the file SOGo answers with something else.
            return null;
        }
    }
}
