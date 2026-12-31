using System.Net.Http;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;

namespace Cowlook.Core.Configuration;

/// <summary>
/// Lets an HTTP client reach a web server at another place than its address says, for example by the name of its container. Everything
/// else stays as the address has it: what the server is asked for, and the name its certificate must carry.
/// </summary>
public static class WebDetour
{
    /// <param name="endpoint">Where the server really is, or null for the usual way.</param>
    public static void Apply(SocketsHttpHandler handler, EndpointOptions? endpoint)
    {
        if (endpoint is null)
        {
            return;
        }

        handler.ConnectCallback = async (_, cancellationToken) =>
        {
            var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            try
            {
                await socket.ConnectAsync(endpoint.Host, endpoint.Port, cancellationToken);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        };
        if (endpoint.ServerName is { } name)
        {
            // The handler always asks for the name in the address. A certificate for the other name the operator has given is as good, if nothing else is wrong with it.
            handler.SslOptions.RemoteCertificateValidationCallback = (_, certificate, _, errors) => errors == SslPolicyErrors.None
                || (errors == SslPolicyErrors.RemoteCertificateNameMismatch && certificate is X509Certificate2 shown && shown.MatchesHostname(name));
        }
    }
}
