using System.Net;
using System.Net.Http;
using Cowlook.Core.Mail;
using Cowlook.Providers.Dav.Protocol;

namespace Cowlook.Providers.Dav;

/// <summary>Asks for the root of the DAV service without a password. That it wants one is the right answer.</summary>
internal sealed class DavProbe(DavOptions options) : IMailServerProbe
{
    private static readonly TimeSpan TimeLimit = TimeSpan.FromSeconds(10);

    public async Task<IReadOnlyList<ServiceProbe>> ProbeAsync(CancellationToken cancellationToken)
    {
        const string Service = "dav";
        var address = options.BaseUrl;
        using var http = new HttpClient(DavClient.CreateHandler(options, connectionLifetime: TimeSpan.Zero)) { Timeout = TimeLimit };
        try
        {
            using var response = await http.GetAsync(address, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            return [response.StatusCode is HttpStatusCode.NotFound or >= HttpStatusCode.InternalServerError
                ? new(Service, address.AbsoluteUri, $"answers with {(int)response.StatusCode}", ProbeFailure.Unexpected) : new(Service, address.AbsoluteUri)];
        }
        catch (Exception exception) when (exception is HttpRequestException || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return [await ProbeReport.ExplainAsync(Service, address.Host, address.Port, address.Host, exception, cancellationToken)];
        }
    }
}
