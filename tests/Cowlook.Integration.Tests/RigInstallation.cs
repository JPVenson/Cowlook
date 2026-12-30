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
    public const string TrustAnchor = "/mnt/mailcow-rig/opt/rig-ca/ca.pem";
    private const string Token = "a-token-between-server-and-broker-only";

    private readonly string _label = $"rig-{Guid.NewGuid():N}";
    private readonly string _root = Path.Combine(AppContext.BaseDirectory, $"rig-{Guid.NewGuid():N}");
    private readonly HttpClient _api = new(CreateHandler()) { BaseAddress = new(Mailcow, "api/v1/"), DefaultRequestHeaders = { { "X-API-Key", "rig-rig-rig-rig-rig" } } };
    private readonly Dictionary<string, string> _environment = [];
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

    /// <summary>The address of this machine as mailcow sees it.</summary>
    public static async Task<IPAddress> FindGatewayAsync()
    {
        using var process = Process.Start(new ProcessStartInfo("docker", ["inspect", "cowlook-mailcow-rig", "--format", "{{range .NetworkSettings.Networks}}{{.Gateway}}{{end}}"]) { RedirectStandardOutput = true })!;
        var answer = await process.StandardOutput.ReadToEndAsync();
        await process.WaitForExitAsync();
        return IPAddress.Parse(answer.Trim());
    }

    /// <summary>Puts messages where mailcow's spam filter does. No call of its API can.</summary>
    /// <returns>Their numbers, in the same order.</returns>
    public async Task<int[]> HoldBackAsync(params (string Mailbox, string Subject)[] messages)
    {
        var start = new ProcessStartInfo("docker", ["exec", "-i", "cowlook-mailcow-rig", "sh", "-c",
            "cd /opt/mailcow-dockerized; . ./mailcow.conf; docker compose exec -T mysql-mailcow mysql -u$DBUSER -p$DBPASS $DBNAME"]) { RedirectStandardInput = true, RedirectStandardError = true };
        using var process = Process.Start(start)!;
        foreach (var (mailbox, subject) in messages)
        {
            var message = $"From: Sender <sender@elsewhere.example>\\r\\nTo: {mailbox}\\r\\nSubject: {subject}\\r\\nMessage-ID: <{Guid.NewGuid():N}@elsewhere.example>\\r\\nMIME-Version: 1.0\\r\\n"
                + "Content-Type: text/html\\r\\n\\r\\n<p>Held <a href=\"https://elsewhere.example/\">back</a></p>\\r\\n";
            await process.StandardInput.WriteLineAsync($"INSERT INTO quarantine (qid, subject, score, action, symbols, sender, rcpt, domain, msg, qhash) VALUES ('RIG', '{subject}', 17.5, 'reject', '[]', 'sender@elsewhere.example', '{mailbox}', 'rig.test', '{message}', '{Guid.NewGuid():N}');");
        }

        process.StandardInput.Close();
        var errors = await process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        Assert.True(process.ExitCode == 0, errors);
        var items = (await CallAsync("get/quarantine/all"))!.AsArray();
        return [.. messages.Select(message => (int)items.Single(item => (string)item!["subject"]! == message.Subject)!["id"]!)];
    }

    public async ValueTask DisposeAsync()
    {
        await Server.DisposeAsync();
        _broker?.Kill();
        _broker?.Dispose();
        if (_clientNumber is not null)
        {
            await CallAsync("delete/oauth2-client", new[] { _clientNumber });
            await RemoveAppPasswordsAsync();
        }

        _api.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    /// <summary>The mailcow stays from run to run, and what the tests have created there must not pile up.</summary>
    private async Task RemoveAppPasswordsAsync()
    {
        foreach (var mailbox in (await CallAsync("get/mailbox/all"))!.AsArray())
        {
            if (await CallAsync($"get/app-passwd/all/{mailbox!["username"]}") is JsonArray entries
                && entries.Where(entry => ((string)entry!["name"]!).Contains(_label, StringComparison.Ordinal)).Select(entry => entry!["id"]!.ToString()).ToArray() is { Length: > 0 } ids)
            {
                await CallAsync("delete/app-passwd", ids);
            }
        }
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
            ("Cowlook:BackEnds:mailcow:Tls:TrustAnchorFile", TrustAnchor), ("Cowlook:BackEnds:mailcow:Quarantine:Enabled", "true"),
            ("Cowlook:BackEnds:mailcow:TemporaryAddresses:Enabled", "true"),
            ("Cowlook:BackEnds:mailcow:SpamFilter:Enabled", "true"),
            ("Cowlook:BackEnds:mailcow:Credentials:AppPassword:InstanceLabel", _label),

            // The same server once more as one of somebody else, with the ways that are usual there.
            ("Cowlook:BackEnds:other:Type", "imap"), ("Cowlook:BackEnds:other:Linkable", "true"),
            ("Cowlook:BackEnds:other:Hostname", Mailcow.Host), ("Cowlook:BackEnds:other:Tls:TrustAnchorFile", TrustAnchor),
            ("Cowlook:BackEnds:other:Imap:Port", "993"), ("Cowlook:BackEnds:other:Imap:Security", "Tls"),
            ("Cowlook:BackEnds:other:Smtp:Port", "587"), ("Cowlook:BackEnds:other:Smtp:Security", "StartTls"),
            ("Cowlook:BackEnds:other:Sieve:Host", Mailcow.Host), ("Cowlook:BackEnds:other:Sieve:Port", "4190"), ("Cowlook:BackEnds:other:Sieve:Security", "StartTls"),
            ("Cowlook:BackEnds:other:Dav:BaseUrl", $"https://{Mailcow.Host}/SOGo/dav/")
        ];
        (_environment["ASPNETCORE_ENVIRONMENT"], _environment["COWLOOK_ROOT_DIRECTORY"], _environment["COWLOOK_CONFIG_FILE"]) = ("Development", _root, "");
        foreach (var (key, value) in settings)
        {
            _environment[key.Replace(":", "__", StringComparison.Ordinal)] = value;
        }

        _broker = Process.Start(Prepare(["broker"], []))!;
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
        var database = await server.CreateDatabaseAsync();
        (_environment["Cowlook__Storage__Database__ConnectionString"], var password) = server.GetAccess(database);
        await WriteSecretAsync("db.password", password);
        Server = server.StartAnother(database, null,
            [.. settings, ("Cowlook:Broker:TokenFile", Path.Combine(_root, "secrets", "server.token"))]);

        // The factory is not safe against parallel first use.
        using var warmUp = Server.CreateClient();
    }

    /// <summary>Runs a command as the operator does, with the settings of this installation.</summary>
    public async Task<(int ExitCode, string Output)> RunAsync(string command, params (string Key, string Value)[] changes)
    {
        var start = Prepare(command.Split(' '), changes);
        (start.RedirectStandardOutput, start.RedirectStandardError) = (true, true);
        using var process = Process.Start(start)!;
        var errors = process.StandardError.ReadToEndAsync();
        var output = await process.StandardOutput.ReadToEndAsync();
        await process.WaitForExitAsync();
        return (process.ExitCode, output + await errors);
    }

    /// <returns>The key and the file for a setting that names it.</returns>
    public async Task<(string Key, string Value)> WriteOtherSecretAsync(string key, string value)
    {
        var name = $"other-{Guid.NewGuid():N}";
        await WriteSecretAsync(name, value);
        return (key, Path.Combine(_root, "secrets", name));
    }

    private ProcessStartInfo Prepare(string[] arguments, (string Key, string Value)[] changes)
    {
        var start = new ProcessStartInfo("dotnet", [typeof(Program).Assembly.Location, .. arguments]) { WorkingDirectory = _root };
        foreach (var (key, value) in _environment.Select(entry => (entry.Key, entry.Value)).Concat(changes.Select(change => (change.Key.Replace(":", "__", StringComparison.Ordinal), change.Value))))
        {
            start.Environment[key] = value;
        }

        return start;
    }

    private Task WriteSecretAsync(string name, string value) => File.WriteAllTextAsync(Path.Combine(_root, "secrets", name), value);

    private static int FindFreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
}
