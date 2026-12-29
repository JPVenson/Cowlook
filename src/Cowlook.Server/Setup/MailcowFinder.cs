using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;

namespace Cowlook.Server.Setup;

/// <summary>Finds out where mailcow is, before anybody is asked. It looks at certificates only and sends nothing.</summary>
internal static class MailcowFinder
{
    private const int Https = 443, Imaps = 993;
    private static readonly TimeSpan TimeLimit = TimeSpan.FromSeconds(4);

    public static async Task<MailcowPlace> LocateAsync(string host, IPAddress? gateway)
    {
        var resolving = ResolveAsync(host);
        var shown = gateway is null ? [null, null] : await Task.WhenAll(ReadCertificateAsync(gateway, Https, host), ReadCertificateAsync(gateway, Imaps, host));
        var address = await resolving;

        // Only the pages would also be here if a proxy of this host stood in front of a mailcow elsewhere.
        return shown is [{ } pages, { } mail] ? new(IsHere: true, ServesPages: pages == mail, address) : new(IsHere: false, ServesPages: false, address);
    }

    private static async Task<string?> ResolveAsync(string host)
    {
        using var limit = new CancellationTokenSource(TimeLimit);
        try
        {
            var addresses = await Dns.GetHostAddressesAsync(host, limit.Token);
            return (addresses.FirstOrDefault(address => address.AddressFamily == AddressFamily.InterNetwork) ?? addresses.FirstOrDefault())?.ToString();
        }
        catch (Exception exception) when (exception is SocketException or OperationCanceledException)
        {
            return null;
        }
    }

    /// <returns>The fingerprint of a certificate for this name, or null. Who has signed it is the business of the check.</returns>
    private static async Task<string?> ReadCertificateAsync(IPAddress address, int port, string host)
    {
        using var limit = new CancellationTokenSource(TimeLimit);
        string? fingerprint = null;
        try
        {
            using var client = new TcpClient(address.AddressFamily);
            await client.ConnectAsync(address, port, limit.Token);
            await using var stream = new SslStream(client.GetStream());
            await stream.AuthenticateAsClientAsync(new SslClientAuthenticationOptions { TargetHost = host, RemoteCertificateValidationCallback = Look }, limit.Token);
        }
        catch (Exception exception) when (exception is SocketException or IOException or AuthenticationException or OperationCanceledException)
        {
            // Nobody is there, or the look is over: it ends with a refusal.
        }

        return fingerprint;

        bool Look(object sender, X509Certificate? certificate, X509Chain? chain, SslPolicyErrors errors)
        {
            fingerprint = certificate is X509Certificate2 shown && shown.MatchesHostname(host) ? shown.Thumbprint : null;
            return false;
        }
    }
}
