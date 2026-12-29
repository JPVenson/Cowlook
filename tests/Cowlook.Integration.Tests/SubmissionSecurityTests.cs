using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Cowlook.Core.Configuration;
using Cowlook.Core.Credentials;
using Cowlook.Core.Mail;
using Cowlook.Providers.Imap;
using Xunit;

namespace Cowlook.Integration.Tests;

/// <summary>A connection that begins readable never carries a password before it is encrypted (WP-502).</summary>
public sealed class SubmissionSecurityTests : IDisposable
{
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;
    private readonly string _anchor = Path.Combine(AppContext.BaseDirectory, $"{Guid.NewGuid():N}.pem");
    private readonly X509Certificate2 _certificate = CreateCertificate();

    public SubmissionSecurityTests() => File.WriteAllText(_anchor, _certificate.ExportCertificatePem());

    public void Dispose()
    {
        _certificate.Dispose();
        File.Delete(_anchor);
    }

    [Fact]
    public async Task Everything_that_matters_is_said_after_the_encryption()
    {
        using var server = new FakeSubmission(certificate: _certificate);
        var transport = Open(server.Port, "localhost");
        await using var message = new MemoryStream("Subject: one\r\n\r\nHello\r\n"u8.ToArray());
        var result = await transport.SubmitAsync(Credential, new("me@example.test", ["ann@example.org"], message, message.Length), () => Task.CompletedTask, _token);
        Assert.Equal(SubmissionOutcome.Accepted, result.Outcome);
        Assert.Equal("me", Assert.Single(server.Received).UserName);
        Assert.Equal(104857600, await transport.GetMaxSizeAsync("other", _token));
    }

    [Theory]
    [InlineData(false, true, "localhost", "220 2.0.0 go on")] // The offer is missing, perhaps because somebody has taken it out.
    [InlineData(true, false, "localhost", "220 2.0.0 go on")] // Nobody trusts the certificate.
    [InlineData(true, true, "another.example", "220 2.0.0 go on")] // It belongs to another server.
    [InlineData(true, true, "localhost", "454 4.7.0 not now")]
    [InlineData(true, true, "localhost", "220 2.0.0 go on\r\n250 AUTH PLAIN")] // Said too early, by whoever sits in between.
    public async Task Without_a_connection_that_can_be_trusted_nothing_is_sent(bool offers, bool isTrusted, string name, string answer)
    {
        using var server = new FakeSubmission(certificate: offers ? _certificate : null, answer: answer);
        await using var message = new MemoryStream("Subject: one\r\n\r\nHello\r\n"u8.ToArray());
        var result = await Open(server.Port, name, isTrusted).SubmitAsync(Credential, new("me@example.test", ["ann@example.org"], message, message.Length), () => Task.CompletedTask, _token);
        Assert.Equal(SubmissionOutcome.Postponed, result.Outcome);
        Assert.Empty(server.Received);
        Assert.Empty(server.SignIns);
    }

    private static BackEndCredential Credential => new("me", "secret", "grant", "other");

    private SmtpTransport Open(int port, string name, bool isTrusted = true)
    {
        var endpoint = new EndpointOptions("localhost", port) { Security = TransportSecurity.StartTls, ServerName = name };
        var server = new BackEndOptions("other", "imap", "Other", "localhost", new("https://localhost/"), null, isTrusted ? _anchor : null,
            new("", new("", ""), new("", ""), ""), new(endpoint, 1), endpoint, new(true, true, false), new(null)) { IsLinkable = true };
        return new(new ServerConnectors(new(server, [])));
    }

    private static X509Certificate2 CreateCertificate()
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest("CN=localhost", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var names = new SubjectAlternativeNameBuilder();
        names.AddDnsName("localhost");
        names.AddIpAddress(IPAddress.Loopback);
        request.CertificateExtensions.Add(names.Build());
        using var created = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
        return X509CertificateLoader.LoadPkcs12(created.Export(X509ContentType.Pkcs12), null);
    }
}
