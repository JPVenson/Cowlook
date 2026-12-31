using System.Net.Http;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using Cowlook.Core.Configuration;

namespace Cowlook.Core.Mail;

/// <summary>Says in words an operator can use why a connection failed.</summary>
public static class ProbeReport
{
    private static readonly TimeSpan TimeLimit = TimeSpan.FromSeconds(5);

    /// <summary>An address, and where it is reached if that is another place.</summary>
    public static string Describe(Uri address, EndpointOptions? endpoint) => endpoint is null ? address.AbsoluteUri : $"{address.AbsoluteUri} at {endpoint.Host}:{endpoint.Port}";

    /// <summary>The same for a web server.</summary>
    public static Task<ServiceProbe> ExplainAsync(string service, Uri address, EndpointOptions? endpoint, Exception exception, CancellationToken cancellationToken) =>
        ExplainAsync(service, endpoint?.Host ?? address.Host, endpoint?.Port ?? address.Port, endpoint?.ServerName ?? address.Host, exception, cancellationToken);

    /// <param name="serverName">Which name the certificate must have.</param>
    public static async Task<ServiceProbe> ExplainAsync(string service, string host, int port, string serverName, Exception exception, CancellationToken cancellationToken)
    {
        var endpoint = $"{host}:{port}";
        var causes = Unfold(exception).ToList();
        if (causes.Any(cause => cause is SocketException { SocketErrorCode: SocketError.HostNotFound or SocketError.NoData or SocketError.TryAgain }
            or HttpRequestException { HttpRequestError: HttpRequestError.NameResolutionError }))
        {
            return new(service, endpoint, $"the name {host} is not known here", ProbeFailure.UnknownName);
        }

        if (causes.OfType<AuthenticationException>().FirstOrDefault() is { } refused)
        {
            var certificate = await DescribeCertificateAsync(host, port, serverName, cancellationToken);
            return new(service, endpoint, $"the certificate is not accepted for {serverName}{(certificate is null ? $": {refused.Message}" : $"; it {certificate}")}", ProbeFailure.Certificate);
        }

        return new(service, endpoint, causes[^1] is OperationCanceledException or TimeoutException ? "no answer in time" : causes[^1].Message, ProbeFailure.NoConnection);
    }

    private static IEnumerable<Exception> Unfold(Exception exception)
    {
        for (var next = exception; next is not null; next = next.InnerException)
        {
            yield return next;
        }
    }

    /// <summary>Asks once more, only to look at what the server shows. Nothing is sent over this connection.</summary>
    private static async Task<string?> DescribeCertificateAsync(string host, int port, string serverName, CancellationToken cancellationToken)
    {
        string? description = null;
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(TimeLimit);
        try
        {
            using var client = new TcpClient();
            await client.ConnectAsync(host, port, limit.Token);
            await using var stream = new SslStream(client.GetStream());
            await stream.AuthenticateAsClientAsync(new SslClientAuthenticationOptions { TargetHost = serverName, RemoteCertificateValidationCallback = Look }, limit.Token);
        }
        catch (Exception exception) when (exception is AuthenticationException or IOException or SocketException
            || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            // It was refused again, as intended.
        }

        return description;

        bool Look(object sender, X509Certificate? shown, X509Chain? chain, SslPolicyErrors errors)
        {
            if (shown is X509Certificate2 certificate)
            {
                var names = certificate.Extensions.OfType<X509SubjectAlternativeNameExtension>().SelectMany(extension => extension.EnumerateDnsNames()).Take(20).ToList();
                description = $"is for {(names.Count == 0 ? certificate.Subject : string.Join(", ", names))}, from {certificate.Issuer}, and valid until {certificate.NotAfter.ToUniversalTime():yyyy-MM-dd}";
            }

            return false;
        }
    }
}
