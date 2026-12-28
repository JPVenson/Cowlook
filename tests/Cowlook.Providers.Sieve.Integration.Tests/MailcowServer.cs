using System.Security.Cryptography.X509Certificates;
using Cowlook.Core.Configuration;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Rules;
using MailKit;
using MailKit.Net.Imap;
using MailKit.Net.Smtp;
using MailKit.Security;

namespace Cowlook.Providers.Sieve.Integration.Tests;

/// <summary>The mailcow of <c>scripts/mailcow-rig.sh</c>, with its certificates and its own filters before and after the user's.</summary>
public sealed class MailcowServer : MailServer
{
    public const string TrustAnchorFile = "/mnt/mailcow-rig/opt/rig-ca/ca.pem";

    /// <summary>In the domain of the mailbox under test.</summary>
    public const string Colleague = "any@rig.test";

    /// <summary>Receives everything for the domain of <see cref="Outsider"/>.</summary>
    public const string OutsiderMailbox = "catchall@rig.test";
    public const string Outsider = "someone@second.test";

    private const string Host = "mail.rig.test";

    public override string User => "plain@rig.test";

    public override string Password => "rig-only-Passw0rd";

    internal override FilterAccount Account { get; } = new(
        AccountId.New(), new EndpointOptions(Host, 4190), _ => ValueTask.FromResult(new FilterCredential("plain@rig.test", "rig-only-Passw0rd")))
    {
        TrustAnchorFile = TrustAnchorFile
    };

    internal override Task ConnectImapAsync(ImapClient client)
    {
        Trust(client);
        return client.ConnectAsync(Host, 993, SecureSocketOptions.SslOnConnect);
    }

    internal override Task ConnectSmtpAsync(SmtpClient client)
    {
        Trust(client);
        return client.ConnectAsync(Host, 465, SecureSocketOptions.SslOnConnect, Token);
    }

    private static void Trust(MailService client)
    {
        client.CheckCertificateRevocation = false;
        client.ServerCertificateValidationCallback = (_, certificate, _, errors) =>
        {
            using var chain = new X509Chain();
            chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
            chain.ChainPolicy.CustomTrustStore.ImportFromPemFile(TrustAnchorFile);
            chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
            return (errors & System.Net.Security.SslPolicyErrors.RemoteCertificateNameMismatch) == 0 && certificate is X509Certificate2 leaf && chain.Build(leaf);
        };
    }
}
