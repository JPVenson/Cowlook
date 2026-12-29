using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using Cowlook.Core.Configuration;
using Cowlook.Core.Errors;

namespace Cowlook.Providers.Imap;

/// <summary>
/// Opens connections to the mail server. cowlook makes socket and TLS itself: MailKit sets no TCP keep-alive, and the
/// certificate has to carry the configured name whatever the host is called (D-64).
/// </summary>
internal sealed class ServerConnector(BackEndOptions backEnd)
{
    private static readonly TimeSpan TimeLimit = TimeSpan.FromSeconds(10);
    private readonly X509ChainPolicy? _policy = CreatePolicy(backEnd.TrustAnchorFile);

    public BackEndOptions Server => backEnd;

    /// <summary>Which name the certificate must have.</summary>
    public string NameOf(EndpointOptions endpoint) => endpoint.ServerName ?? backEnd.Hostname;

    /// <param name="silence">
    /// How long the server may say nothing, or not take what it gets. It has to be longer than any wait a protocol has of its own.
    /// </param>
    public async Task<Stream> OpenAsync(EndpointOptions endpoint, TimeSpan silence, CancellationToken cancellationToken) =>
        new TimeLimitedStream(await OpenAsync(endpoint, cancellationToken), silence);

    /// <returns>An encrypted connection, unless the endpoint says otherwise.</returns>
    public async Task<Stream> OpenAsync(EndpointOptions endpoint, CancellationToken cancellationToken)
    {
        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            socket.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.KeepAlive, true);
            socket.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveTime, 60);
            socket.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveInterval, 15);
            socket.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveRetryCount, 4);
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            limit.CancelAfter(TimeLimit);
            await socket.ConnectAsync(endpoint.Host, endpoint.Port, limit.Token);
            var network = new NetworkStream(socket, ownsSocket: true);
            return endpoint.Security == TransportSecurity.Tls ? await EncryptAsync(network, endpoint, limit.Token) : network;
        }
        catch (Exception exception) when (IsFailure(exception, cancellationToken))
        {
            socket.Dispose();
            throw Unreachable(endpoint, exception);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    /// <summary>Encrypts a connection after the server has agreed to it.</summary>
    public async Task<Stream> SecureAsync(Stream open, EndpointOptions endpoint, CancellationToken cancellationToken)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(TimeLimit);
        try
        {
            return await EncryptAsync(open, endpoint, limit.Token);
        }
        catch (Exception exception) when (IsFailure(exception, cancellationToken))
        {
            throw Unreachable(endpoint, exception);
        }
    }

    private static bool IsFailure(Exception exception, CancellationToken cancellationToken) => exception is SocketException or IOException or AuthenticationException
        || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested);

    private static BackEndUnavailableException Unreachable(EndpointOptions endpoint, Exception exception) =>
        new($"{endpoint.Host}:{endpoint.Port} cannot be reached: {exception.Message}", exception);

    private async Task<SslStream> EncryptAsync(Stream open, EndpointOptions endpoint, CancellationToken cancellationToken)
    {
        var secure = new SslStream(open);
        try
        {
            await secure.AuthenticateAsClientAsync(
                new SslClientAuthenticationOptions { TargetHost = NameOf(endpoint), CertificateChainPolicy = _policy?.Clone() }, cancellationToken);
            return secure;
        }
        catch
        {
            await secure.DisposeAsync();
            throw;
        }
    }

    private static X509ChainPolicy? CreatePolicy(string? trustAnchorFile)
    {
        if (trustAnchorFile is null)
        {
            return null;
        }

        var policy = new X509ChainPolicy { TrustMode = X509ChainTrustMode.CustomRootTrust, RevocationMode = X509RevocationMode.NoCheck };
        policy.CustomTrustStore.ImportFromPemFile(trustAnchorFile);
        return policy;
    }
}
