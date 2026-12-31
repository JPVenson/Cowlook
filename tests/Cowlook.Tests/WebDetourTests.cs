using System.Net;
using System.Net.Http;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Cowlook.Core.Configuration;
using Xunit;

namespace Cowlook.Tests;

/// <summary>A web server that is not where its address leads.</summary>
public sealed class WebDetourTests
{
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("mail.example.org", null, true)]
    [InlineData("inside.example.org", null, false)]
    [InlineData("inside.example.org", "inside.example.org", true)]
    [InlineData("inside.example.org", "other.example.org", false)]
    public async Task It_is_asked_as_its_address_says_and_must_have_one_of_the_two_names(string certified, string? serverName, bool isAccepted)
    {
        using var certificate = CreateCertificate(certified);
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var serving = ServeAsync(listener, certificate);
        using var client = CreateClient(certificate, new("127.0.0.1", ((IPEndPoint)listener.LocalEndpoint).Port) { ServerName = serverName });
        if (isAccepted)
        {
            Assert.Equal("Hello", await client.GetStringAsync("https://mail.example.org/path", _token));
            Assert.Equal(("mail.example.org", "GET /path HTTP/1.1", "Host: mail.example.org"), await serving);
            return;
        }

        var refused = await Assert.ThrowsAsync<HttpRequestException>(() => client.GetStringAsync("https://mail.example.org/path", _token));
        Assert.IsType<AuthenticationException>(refused.InnerException);
    }

    [Fact]
    public async Task A_certificate_nobody_knows_is_refused_whatever_name_it_has()
    {
        using var certificate = CreateCertificate("inside.example.org");
        using var other = CreateCertificate("inside.example.org");
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        _ = ServeAsync(listener, certificate);
        using var client = CreateClient(other, new("127.0.0.1", ((IPEndPoint)listener.LocalEndpoint).Port) { ServerName = "inside.example.org" });
        await Assert.ThrowsAsync<HttpRequestException>(() => client.GetStringAsync("https://mail.example.org/", _token));
    }

    [Fact]
    public void Without_another_place_nothing_changes()
    {
        using var handler = new SocketsHttpHandler();
        WebDetour.Apply(handler, null);
        Assert.Null(handler.ConnectCallback);
    }

    private static HttpClient CreateClient(X509Certificate2 trusted, EndpointOptions endpoint)
    {
        var policy = new X509ChainPolicy { TrustMode = X509ChainTrustMode.CustomRootTrust, RevocationMode = X509RevocationMode.NoCheck };
        policy.CustomTrustStore.Add(trusted);
        var handler = new SocketsHttpHandler { UseProxy = false, SslOptions = new() { CertificateChainPolicy = policy } };
        WebDetour.Apply(handler, endpoint);
        return new(handler);
    }

    /// <returns>The name the client has asked for while it encrypted, its request and its host.</returns>
    private async Task<(string Name, string Request, string Host)> ServeAsync(TcpListener listener, X509Certificate2 certificate)
    {
        using var client = await listener.AcceptTcpClientAsync(_token);
        await using var stream = new SslStream(client.GetStream());
        await stream.AuthenticateAsServerAsync(new SslServerAuthenticationOptions { ServerCertificate = certificate }, _token);
        using var reader = new StreamReader(stream, leaveOpen: true);
        var lines = new List<string>();
        while (await reader.ReadLineAsync(_token) is { Length: > 0 } line)
        {
            lines.Add(line);
        }

        await stream.WriteAsync("HTTP/1.1 200 OK\r\nContent-Length: 5\r\nConnection: close\r\n\r\nHello"u8.ToArray(), _token);
        return (stream.TargetHostName, lines[0], lines.Single(line => line.StartsWith("Host:", StringComparison.Ordinal)));
    }

    private static X509Certificate2 CreateCertificate(string host)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest($"CN={host}", key, HashAlgorithmName.SHA256);
        var names = new SubjectAlternativeNameBuilder();
        names.AddDnsName(host);
        request.CertificateExtensions.Add(names.Build());
        return request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
    }
}
