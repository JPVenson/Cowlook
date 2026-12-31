using System.Net.Security;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Cowlook.Providers.Sieve.Protocol;

/// <summary>
/// The certificate has to carry the host name and lead to a root this machine or the installation trusts. There is no switch
/// to turn that off (D-64). Revocation is not checked, because the server has no route to revocation services (D-51).
/// </summary>
internal static class CertificateCheck
{
    /// <param name="name">The name the certificate is expected to have.</param>
    /// <param name="host">Where the operator says the server is. A certificate for this name is as good.</param>
    public static SslClientAuthenticationOptions OptionsFor(string name, string host, string? trustAnchorFile)
    {
        var options = new SslClientAuthenticationOptions
        {
            TargetHost = name,
            EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13,
            CertificateChainPolicy = new X509ChainPolicy { RevocationMode = X509RevocationMode.NoCheck, DisableCertificateDownloads = true }
        };
        if (trustAnchorFile is not null || host != name)
        {
            var anchors = trustAnchorFile is null ? [] : Load(trustAnchorFile);
            options.RemoteCertificateValidationCallback = (_, certificate, chain, errors) =>
                IsTrusted(certificate, chain, certificate is X509Certificate2 shown && shown.MatchesHostname(host) ? errors & ~SslPolicyErrors.RemoteCertificateNameMismatch : errors, anchors);
        }

        return options;
    }

    private static X509Certificate2Collection Load(string file)
    {
        try
        {
            var anchors = new X509Certificate2Collection();
            anchors.ImportFromPemFile(file);
            return anchors;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or CryptographicException)
        {
            throw new ManageSieveException(ManageSieveError.Insecure, "The file with the additional root certificates is unreadable.", inner: exception);
        }
    }

    // The additional roots do not replace those of the system. They get a say only when the name is right and the chain is not.
    private static bool IsTrusted(X509Certificate? certificate, X509Chain? chain, SslPolicyErrors errors, X509Certificate2Collection anchors)
    {
        if (errors != SslPolicyErrors.RemoteCertificateChainErrors || anchors.Count == 0 || certificate is not X509Certificate2 leaf)
        {
            return errors == SslPolicyErrors.None;
        }

        using var second = new X509Chain();
        second.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
        second.ChainPolicy.CustomTrustStore.AddRange(anchors);
        second.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
        second.ChainPolicy.DisableCertificateDownloads = true;
        second.ChainPolicy.ApplicationPolicy.Add(new Oid("1.3.6.1.5.5.7.3.1"));
        if (chain is not null)
        {
            second.ChainPolicy.ExtraStore.AddRange(chain.ChainPolicy.ExtraStore);
            foreach (var element in chain.ChainElements)
            {
                second.ChainPolicy.ExtraStore.Add(element.Certificate);
            }
        }

        return second.Build(leaf);
    }
}
