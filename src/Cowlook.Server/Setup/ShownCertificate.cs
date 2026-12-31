using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace Cowlook.Server.Setup;

/// <summary>The certificate a server shows. Looking at it sends nothing and trusts nobody.</summary>
/// <param name="Name">The first of the names somebody asked for that it covers, or null.</param>
/// <param name="IsTrusted">An authority this container knows has signed it.</param>
internal sealed record ShownCertificate(string Thumbprint, string? Name, bool IsTrusted)
{
    private static readonly TimeSpan TimeLimit = TimeSpan.FromSeconds(4);

    /// <param name="names">Which names would do, the best first. The server is asked for that one.</param>
    /// <param name="isSieve">ManageSieve begins without encryption.</param>
    /// <returns>Null if nobody is there, or somebody who shows no certificate.</returns>
    public static async Task<ShownCertificate?> ReadAsync(string host, int port, IReadOnlyList<string> names, bool isSieve = false)
    {
        using var limit = new CancellationTokenSource(TimeLimit);
        ShownCertificate? result = null;
        try
        {
            using var client = new TcpClient();
            await client.ConnectAsync(host, port, limit.Token);
            var network = client.GetStream();
            if (isSieve && !await BeginSieveAsync(network, limit.Token))
            {
                return null;
            }

            await using var stream = new SslStream(network);
            await stream.AuthenticateAsClientAsync(new SslClientAuthenticationOptions { TargetHost = names[0], RemoteCertificateValidationCallback = Look }, limit.Token);
        }
        catch (Exception exception) when (exception is SocketException or IOException or AuthenticationException or OperationCanceledException)
        {
            // Nobody is there, or the look is over: it ends with a refusal.
        }

        return result;

        bool Look(object sender, X509Certificate? certificate, X509Chain? chain, SslPolicyErrors errors)
        {
            result = certificate is X509Certificate2 shown
                ? new(shown.Thumbprint, names.FirstOrDefault(name => shown.MatchesHostname(name)), (errors & ~SslPolicyErrors.RemoteCertificateNameMismatch) == SslPolicyErrors.None) : null;
            return false;
        }
    }

    /// <summary>RFC 5804: the server names its abilities, ends with OK, and does the same after the wish for encryption.</summary>
    private static async Task<bool> BeginSieveAsync(NetworkStream stream, CancellationToken cancellationToken)
    {
        if (!await ReadUntilOkAsync(stream, cancellationToken))
        {
            return false;
        }

        await stream.WriteAsync("STARTTLS\r\n"u8.ToArray(), cancellationToken);
        return await ReadUntilOkAsync(stream, cancellationToken);
    }

    /// <summary>Byte for byte, because what follows the last line belongs to the encryption.</summary>
    private static async Task<bool> ReadUntilOkAsync(NetworkStream stream, CancellationToken cancellationToken)
    {
        var (line, next) = (new StringBuilder(), new byte[1]);
        for (var count = 0; count < 8192 && await stream.ReadAsync(next, cancellationToken) == 1; count++)
        {
            if (next[0] != '\n')
            {
                line.Append((char)next[0]);
                continue;
            }

            if (line is not ['"', ..])
            {
                return line.ToString().StartsWith("OK", StringComparison.OrdinalIgnoreCase);
            }

            line.Clear();
        }

        return false;
    }
}
