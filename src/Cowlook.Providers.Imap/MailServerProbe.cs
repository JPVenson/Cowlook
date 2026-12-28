using System.Net.Sockets;
using System.Text;
using Cowlook.Core.Configuration;
using Cowlook.Core.Errors;
using Cowlook.Core.Mail;

namespace Cowlook.Providers.Imap;

/// <summary>Connects, checks the certificate where the connection is encrypted from the start, and waits for the greeting.</summary>
internal sealed class MailServerProbe(BackEndOptions backEnd, ServerConnector connector) : IMailServerProbe
{
    private static readonly TimeSpan TimeLimit = TimeSpan.FromSeconds(10);

    public async Task<IReadOnlyList<ServiceProbe>> ProbeAsync(CancellationToken cancellationToken) => await Task.WhenAll(
        ProbeAsync("imap", backEnd.Imap.Endpoint, "* OK", connector.OpenAsync, cancellationToken),
        ProbeAsync("smtp", backEnd.Smtp, "220", connector.OpenAsync, cancellationToken),

        // Its encryption begins later, after a command.
        ProbeAsync("sieve", backEnd.Filters.Endpoint, "\"", OpenPlainAsync, cancellationToken));

    private static async Task<Stream> OpenPlainAsync(EndpointOptions endpoint, CancellationToken cancellationToken)
    {
        var client = new TcpClient();
        try
        {
            await client.ConnectAsync(endpoint.Host, endpoint.Port, cancellationToken);
            return client.GetStream();
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    private async Task<ServiceProbe> ProbeAsync(string service, EndpointOptions endpoint, string greeting,
        Func<EndpointOptions, CancellationToken, Task<Stream>> open, CancellationToken cancellationToken)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(TimeLimit);
        try
        {
            await using var stream = await open(endpoint, limit.Token);
            var start = new byte[greeting.Length];
            var length = await stream.ReadAtLeastAsync(start, start.Length, throwOnEndOfStream: false, limit.Token);
            var name = $"{endpoint.Host}:{endpoint.Port}";
            return Encoding.ASCII.GetString(start, 0, length) == greeting ? new(service, name) : new(service, name, "something else answers there", ProbeFailure.Unexpected);
        }
        catch (Exception exception) when (exception is SocketException or IOException or BackEndUnavailableException
            || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return await ProbeReport.ExplainAsync(service, endpoint.Host, endpoint.Port, connector.ServerName, exception, cancellationToken);
        }
    }
}
