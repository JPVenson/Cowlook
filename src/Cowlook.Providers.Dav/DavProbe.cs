using System.Net;
using System.Net.Http;
using Cowlook.Core.Mail;
using Cowlook.Providers.Dav.Protocol;

namespace Cowlook.Providers.Dav;

/// <summary>Asks for the root of the DAV service without a password. That it wants one is the right answer.</summary>
/// <param name="label">Tells the servers apart if there are several.</param>
internal sealed class DavProbe(DavOptions options, string label) : IMailServerProbe
{
    private static readonly TimeSpan TimeLimit = TimeSpan.FromSeconds(10);

    public async Task<IReadOnlyList<ServiceProbe>> ProbeAsync(CancellationToken cancellationToken)
    {
        var service = $"dav{label}";
        var address = options.BaseUrl;
        var shown = ProbeReport.Describe(address, options.Endpoint);
        using var http = new HttpClient(DavClient.CreateHandler(options, connectionLifetime: TimeSpan.Zero)) { Timeout = TimeLimit };
        try
        {
            using var response = await http.GetAsync(address, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            return [response.StatusCode is HttpStatusCode.NotFound or >= HttpStatusCode.InternalServerError
                ? new(service, shown, $"answers with {(int)response.StatusCode}", ProbeFailure.Unexpected) : new(service, shown)];
        }
        catch (Exception exception) when (exception is HttpRequestException || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return [await ProbeReport.ExplainAsync(service, address, options.Endpoint, exception, cancellationToken)];
        }
    }
}
