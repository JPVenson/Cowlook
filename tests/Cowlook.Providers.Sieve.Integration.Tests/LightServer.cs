using Cowlook.Core.Configuration;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Rules;
using MailKit.Net.Imap;
using MailKit.Net.Smtp;
using MailKit.Security;

namespace Cowlook.Providers.Sieve.Integration.Tests;

/// <summary>The light mail stack of <c>deploy/dev</c>. It cannot send, so replies and redirects are out of its reach.</summary>
public sealed class LightServer : MailServer
{
    public const string Colleague = "bob@example.test";

    public override string User => "alice@example.test";

    public override string Password => "cowlook-dev-only";

    internal override FilterAccount Account { get; } = new(
        AccountId.New(), new EndpointOptions("127.0.0.1", 14190), _ => ValueTask.FromResult(new FilterCredential("alice@example.test", "cowlook-dev-only")))
    {
        Security = FilterTransportSecurity.NoneForDevelopment
    };

    internal override Task ConnectImapAsync(ImapClient client) => client.ConnectAsync("127.0.0.1", 1143, SecureSocketOptions.None);

    internal override Task ConnectSmtpAsync(SmtpClient client) => client.ConnectAsync("127.0.0.1", 3025, SecureSocketOptions.None, Token);
}
