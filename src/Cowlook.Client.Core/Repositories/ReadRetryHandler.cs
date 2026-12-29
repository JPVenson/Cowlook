using System.Net;

namespace Cowlook.Client.Core.Repositories;

/// <summary>
/// Repeats what only reads, if the server was out of reach for a moment: a train goes through a tunnel, a certificate is renewed, a
/// proxy restarts. Changes are never repeated here, because whoever made them has to know what became of them.
/// </summary>
public sealed class ReadRetryHandler(TimeProvider clock) : DelegatingHandler
{
    private static readonly TimeSpan[] Pauses = [TimeSpan.FromMilliseconds(500), TimeSpan.FromSeconds(2)];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        foreach (var pause in OnlyReads(request) ? Pauses : [])
        {
            try
            {
                var response = await base.SendAsync(request, cancellationToken);
                if (response.StatusCode is not (HttpStatusCode.BadGateway or HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout))
                {
                    return response;
                }

                response.Dispose();
            }
            catch (HttpRequestException)
            {
                // Nobody answered.
            }

            await Task.Delay(pause, clock, cancellationToken);
        }

        return await base.SendAsync(request, cancellationToken);
    }

    /// <summary>Long questions are sent with POST. The stream of events comes back by itself, with pauses of its own.</summary>
    private static bool OnlyReads(HttpRequestMessage request)
    {
        var path = request.RequestUri?.OriginalString.Split('?')[0] ?? "";
        return request.Method == HttpMethod.Get ? !path.EndsWith("/stream", StringComparison.Ordinal)
            : request.Method == HttpMethod.Post && (path.EndsWith("/query", StringComparison.Ordinal) || path.EndsWith("/search", StringComparison.Ordinal) || path.EndsWith("/get", StringComparison.Ordinal)
                || path.EndsWith("/count", StringComparison.Ordinal));
    }
}
