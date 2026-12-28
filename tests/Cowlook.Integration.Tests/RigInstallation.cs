using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace Cowlook.Integration.Tests;

/// <summary>cowlook in front of the real mailcow of scripts/mailcow-rig.sh, with the broker as a process of its own.</summary>
internal sealed class RigInstallation : IAsyncDisposable
{
    public static readonly Uri Mailcow = new("https://mail.rig.test/");
    private const string TrustAnchor = "/mnt/mailcow-rig/opt/rig-ca/ca.pem";
    private const string Token = "a-token-between-server-and-broker-only";

    private readonly string _root = Path.Combine(AppContext.BaseDirectory, $"rig-{Guid.NewGuid():N}");
    private readonly HttpClient _api = new(CreateHandler()) { BaseAddress = new(Mailcow, "api/v1/"), DefaultRequestHeaders = { { "X-API-Key", "rig-rig-rig-rig-rig" } } };
    private Process? _broker;
    private string? _clientNumber;

    public WebApplicationFactory<Program> Server { get; private set; } = null!;

    public static async Task<RigInstallation> StartAsync(CowlookServer server)
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable("COWLOOK_RIG") == "1", "Needs scripts/mailcow-rig.sh up and COWLOOK_RIG=1.");
        var rig = new RigInstallation();
        await rig.StartBrokerAsync(server);
        return rig;
    }

    /// <summary>One browser per person: cookies are kept, redirects are not followed.</summary>
    public static SocketsHttpHandler CreateHandler() => new() { AllowAutoRedirect = false, SslOptions = CreateTls() };

    public static SslClientAuthenticationOptions CreateTls()
    {
        var policy = new X509ChainPolicy { TrustMode = X509ChainTrustMode.CustomRootTrust, RevocationMode = X509RevocationMode.NoCheck };
        policy.CustomTrustStore.ImportFromPemFile(TrustAnchor);
        return new() { TargetHost = Mailcow.Host, CertificateChainPolicy = policy };
    }

    public async Task<JsonNode?> CallAsync(string route, object? body = null)
    {
        using var response = body is null ? await _api.GetAsync(route) : await _api.PostAsJsonAsync(route, body);
        return JsonNode.Parse(await response.Content.ReadAsStringAsync());
    }

    /// <summary>Names of cowlook's entries in mailcow's list of app passwords.</summary>
    public async Task<string[]> ListAppPasswordsAsync(string mailbox) => await CallAsync($"get/app-passwd/all/{mailbox}") is JsonArray entries
        ? [.. entries.Select(entry => (string)entry!["name"]!).Where(name => name.StartsWith("cowlook webmail", StringComparison.Ordinal))]
        : [];

    public async ValueTask DisposeAsync()
    {
        await Server.DisposeAsync();
        _broker?.Kill();
        _broker?.Dispose();
        if (_clientNumber is not null)
        {
            await CallAsync("delete/oauth2-client", new[] { _clientNumber });
        }

        _api.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    private async Task StartBrokerAsync(CowlookServer server)
    {
        foreach (var directory in new[] { "config", "secrets", "keys", "broker" })
        {
            Directory.CreateDirectory(Path.Combine(_root, directory));
        }

        const string publicUrl = "http://localhost:5000/";
        await CallAsync("add/oauth2-client", new { redirect_uri = $"{publicUrl}auth/oauth/mailcow/callback" });
        var client = (await CallAsync("get/oauth2-client/all"))!.AsArray()[^1]!;
        _clientNumber = client["id"]!.ToString();
        await WriteSecretAsync("mailcow-oauth.secret", (string)client["client_secret"]!);
        await WriteSecretAsync("mailcow-api.key", "rig-rig-rig-rig-rig");
        await WriteSecretAsync("broker.token", Token);

        var brokerAddress = $"http://localhost:{FindFreePort()}/";
        (string Key, string Value)[] settings =
        [
            ("Cowlook:Hosting:PublicUrl", publicUrl), ("Cowlook:Broker:Address", brokerAddress),
            ("Cowlook:BackEnds:mailcow:Imap:Port", "993"), ("Cowlook:BackEnds:mailcow:Smtp:Port", "465"), ("Cowlook:BackEnds:mailcow:Sieve:Port", "4190"),
            ("Cowlook:BackEnds:mailcow:Type", "mailcow"), ("Cowlook:BackEnds:mailcow:Hostname", Mailcow.Host),
            ("Cowlook:BackEnds:mailcow:Dav:BaseUrl", new Uri(Mailcow, "SOGo/dav/").AbsoluteUri), ("Cowlook:BackEnds:mailcow:Dav:MaxConcurrentRequests", "4"),
            ("Cowlook:BackEnds:mailcow:OAuth2:ClientId", (string)client["client_id"]!),
            ("Cowlook:BackEnds:mailcow:Tls:TrustAnchorFile", TrustAnchor),
            ("Cowlook:BackEnds:mailcow:Credentials:AppPassword:InstanceLabel", $"rig-{Guid.NewGuid():N}")
        ];
        var start = new ProcessStartInfo("dotnet", [typeof(Program).Assembly.Location, "broker"]) { WorkingDirectory = _root };
        start.Environment["ASPNETCORE_ENVIRONMENT"] = "Development";
        start.Environment["COWLOOK_ROOT_DIRECTORY"] = _root;
        start.Environment["COWLOOK_CONFIG_FILE"] = "";
        foreach (var (key, value) in settings)
        {
            start.Environment[key.Replace(":", "__", StringComparison.Ordinal)] = value;
        }

        _broker = Process.Start(start)!;
        using var probe = new HttpClient { BaseAddress = new(brokerAddress) };
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                await probe.GetStringAsync("health");
                break;
            }
            catch (HttpRequestException) when (attempt < 100 && !_broker.HasExited)
            {
                await Task.Delay(100);
            }
        }

        await WriteSecretAsync("server.token", Token);
        Server = server.StartAnother(await server.CreateDatabaseAsync(), null,
            [.. settings, ("Cowlook:Broker:TokenFile", Path.Combine(_root, "secrets", "server.token"))]);

        // The factory is not safe against parallel first use.
        using var warmUp = Server.CreateClient();
    }

    private Task WriteSecretAsync(string name, string value) => File.WriteAllTextAsync(Path.Combine(_root, "secrets", name), value);

    private static int FindFreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
}
