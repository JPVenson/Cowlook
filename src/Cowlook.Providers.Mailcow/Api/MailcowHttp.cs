using System.Net.Security;
using System.Security.Cryptography.X509Certificates;
using Cowlook.Core.Configuration;

namespace Cowlook.Providers.Mailcow.Api;

/// <summary>
/// Connections to mailcow's web server: always the configured host, with its name checked, no redirects and no cookies. The host can be
/// somewhere else than its name says, for example in a Docker network.
/// </summary>
internal static class MailcowHttp
{
    public static HttpClient CreateClient(BackEndOptions backEnd)
    {
        var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            UseProxy = false,
            ConnectTimeout = TimeSpan.FromSeconds(5),
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
            SslOptions = CreateTls(backEnd.TrustAnchorFile)
        };
        WebDetour.Apply(handler, backEnd.Web);
        var client = new HttpClient(handler)
        {
            BaseAddress = backEnd.WebUrl,
            Timeout = TimeSpan.FromSeconds(15),
            MaxResponseContentBufferSize = 8 * 1024 * 1024
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("cowlook");
        return client;
    }

    private static SslClientAuthenticationOptions CreateTls(string? trustAnchorFile)
    {
        if (trustAnchorFile is null)
        {
            return new();
        }

        var policy = new X509ChainPolicy
        {
            TrustMode = X509ChainTrustMode.CustomRootTrust, RevocationMode = X509RevocationMode.NoCheck
        };
        policy.CustomTrustStore.ImportFromPemFile(trustAnchorFile);
        return new() { CertificateChainPolicy = policy };
    }
}
