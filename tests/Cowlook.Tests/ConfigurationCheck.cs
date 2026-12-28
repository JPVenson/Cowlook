using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Cowlook.Core.Configuration;
using Cowlook.Server.Configuration;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace Cowlook.Tests;

/// <summary>An installation in a directory of its own, validated as the executable does it.</summary>
internal sealed class ConfigurationCheck : IDisposable
{
    /// <summary>The file of architecture/12, section 5.1.</summary>
    public const string Example = """
        // /opt/cowlook/config/cowlook.json : read by server and broker, contains no secret
        {
          "Cowlook": {
            "Hosting": {
              "PublicUrl": "https://webmail.example.org/",
              // The peer cowlook sees: the gateway of its own network "front".
              "TrustedProxies": [ "172.30.0.1" ]
            },
            "BackEnds": {
              "mailcow": {                               // permanent: part of the redirect address
                "Type": "mailcow",
                "DisplayName": "Example Mail",
                "Hostname": "mail.example.org",
                "OAuth2": { "ClientId": "3f9a1c0b7d2e" }
              }
            }
          }
        }
        """;

    public const string DatabasePassword = "canary-database-password";
    public const string BrokerToken = "canary-broker-token-0123456789-0123456789";

    public ConfigurationCheck()
    {
        Root = Path.Combine(AppContext.BaseDirectory, $"installation-{Guid.NewGuid():N}");
        foreach (var directory in new[] { "config", "data", "keys", "secrets" })
        {
            Directory.CreateDirectory(Path.Combine(Root, directory));
        }

        WriteSecret("db.password", DatabasePassword + "\n");
        WriteSecret("broker.token", BrokerToken);
    }

    public string Root { get; }

    public string File => Path.Combine(Root, "config", "cowlook.json");

    /// <summary>Everything that was printed.</summary>
    public string Output { get; private set; } = "";

    /// <summary>Severity, code, key and source of every finding.</summary>
    public IReadOnlyList<(string Code, string Key, string? Source)> Findings { get; private set; } = [];

    public IReadOnlyList<(string Code, string Key, string? Source)> Errors =>
        [.. Findings.Where(finding => finding.Code[0] == 'E').Select(finding => (finding.Code[2..], finding.Key, finding.Source))];

    public string WriteSecret(string name, string value)
    {
        var path = Path.Combine(Root, "secrets", name);
        System.IO.File.WriteAllText(path, value);
        return path;
    }

    public bool Run([NotNullWhen(true)] out CowlookOptions? options, string? file = Example, string environment = "Production",
        params string[] arguments)
    {
        if (file is not null)
        {
            System.IO.File.WriteAllText(File, file);
        }

        // As WebApplication.CreateBuilder does it. An empty value of the variable keeps the machine's own file out.
        var configuration = new ConfigurationManager();
        configuration.AddEnvironmentVariables();
        var parsed = StartupArguments.Parse(["check-config", .. arguments])! with { ConfigurationFile = File, RootDirectory = Root };
        using var output = new StringWriter(CultureInfo.InvariantCulture);
        var isAccepted = StartupConfiguration.TryLoad(configuration, new FakeEnvironment(environment), parsed, output, out options);
        Output = output.ToString();
        Findings = [.. Output.Split('\n').Where(line => line.StartsWith("E ", StringComparison.Ordinal) || line.StartsWith("W ", StringComparison.Ordinal))
            .Select(line => (line[..8], line[9..].Split(' ')[0], line.EndsWith(']') ? line[(line.LastIndexOf('[') + 1)..^1] : null))];
        return isAccepted;
    }

    public void Dispose() => Directory.Delete(Root, recursive: true);

    private sealed class FakeEnvironment(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;
        public string ApplicationName { get; set; } = "Cowlook.Server";
        public string ContentRootPath { get; set; } = "";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
