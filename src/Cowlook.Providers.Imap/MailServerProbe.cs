using System.Net.Sockets;
using System.Text;
using Cowlook.Core.Configuration;
using Cowlook.Core.Errors;
using Cowlook.Core.Mail;

namespace Cowlook.Providers.Imap;

/// <summary>Connects, checks the certificate where the connection is encrypted from the start, and waits for the greeting.</summary>
/// <param name="label">Follows the name of each service, to tell several servers apart.</param>
internal sealed class MailServerProbe(ServerConnector connector, string label) : IMailServerProbe
{
    private static readonly TimeSpan TimeLimit = TimeSpan.FromSeconds(10);

    public async Task<IReadOnlyList<ServiceProbe>> ProbeAsync(CancellationToken cancellationToken)
    {
        var server = connector.Server;
        return await Task.WhenAll(ProbeAsync($"imap{label}", server.Imap.Endpoint, "* OK", cancellationToken), ProbeAsync($"smtp{label}", server.Smtp, "220", cancellationToken));
    }

    private async Task<ServiceProbe> ProbeAsync(string service, EndpointOptions endpoint, string greeting, CancellationToken cancellationToken)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(TimeLimit);
        try
        {
            await using var stream = await connector.OpenAsync(endpoint, limit.Token);
            var start = new byte[greeting.Length];
            var length = await stream.ReadAtLeastAsync(start, start.Length, throwOnEndOfStream: false, limit.Token);
            var name = $"{endpoint.Host}:{endpoint.Port}";
            return Encoding.ASCII.GetString(start, 0, length) == greeting ? new(service, name) : new(service, name, "something else answers there", ProbeFailure.Unexpected);
        }
        catch (Exception exception) when (exception is SocketException or IOException or BackEndUnavailableException
            || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return await ProbeReport.ExplainAsync(service, endpoint.Host, endpoint.Port, connector.NameOf(endpoint), exception, cancellationToken);
        }
    }
}
