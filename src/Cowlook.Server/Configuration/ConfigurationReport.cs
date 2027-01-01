using System.Security.Cryptography;
using System.Text;
using Cowlook.Core.Configuration;
using Cowlook.Core.Mail;
using Cowlook.Server.Services;

namespace Cowlook.Server.Configuration;

/// <summary>Prints the result of the validation for the operator. It never prints a secret.</summary>
internal static class ConfigurationReport
{
    public static void WriteHeader(TextWriter output, IConfigurationRoot configuration, string environment, ConfigurationProcess process)
    {
        var sources = configuration.Providers.OfType<Microsoft.Extensions.Configuration.Json.JsonConfigurationProvider>()
            .Where(provider => provider.GetChildKeys([], null).Any()).Select(provider => provider.Source.Path!)
            .Concat(configuration.Providers.OfType<InstallationFile>().Select(file => file.Name));
        var variables = Environment.GetEnvironmentVariables().Keys.Cast<string>()
            .Count(name => name.StartsWith("Cowlook__", StringComparison.OrdinalIgnoreCase));
        output.WriteLine($"cowlook {BuildInfo.Id}, environment {environment}, process {(process == ConfigurationProcess.Broker ? "broker" : "server")}");
        output.WriteLine($"Sources: {string.Join(" < ", sources)} < {variables} environment variables");
    }

    public static void WriteFindings(TextWriter output, IReadOnlyCollection<ConfigurationFinding> findings)
    {
        foreach (var finding in findings.OrderByDescending(finding => finding.IsError).ThenBy(finding => finding.Code, StringComparer.Ordinal))
        {
            output.WriteLine(finding);
        }
    }

    public static void WriteSummary(TextWriter output, CowlookOptions options, IEnumerable<EffectiveSetting> settings)
    {
        var hosting = options.Hosting;
        output.WriteLine($"Public URL {hosting.PublicUrl}{(hosting.AdditionalUrls.Count == 0 ? "" : $", also {string.Join(", ", hosting.AdditionalUrls)}")}. Trusted proxies: {(hosting.TrustedProxies.Count == 0 ? "none" : string.Join(", ", hosting.TrustedProxies))}");
        output.WriteLine($"Session: idle {options.Session.IdleTimeout:c}, absolute {options.Session.AbsoluteTimeout:c}. Broker {options.Broker.Address}");
        if (options.BackEnd is { } backEnd)
        {
            output.WriteLine($"Back end {backEnd.Id} [{backEnd.Type}] {ProbeReport.Describe(backEnd.WebUrl, backEnd.Web)}");
            if (backEnd.Dav is { } calendars && (calendars.Endpoint != backEnd.Web || calendars.BaseUrl.Authority != backEnd.WebUrl.Authority))
            {
                output.WriteLine($"  dav {ProbeReport.Describe(calendars.BaseUrl, calendars.Endpoint)}");
            }

            output.WriteLine($"  imap {backEnd.Imap.Endpoint.Host}:{backEnd.Imap.Endpoint.Port}, at most {backEnd.Imap.MaxConnections} connections"
                + $" | smtp {backEnd.Smtp.Host}:{backEnd.Smtp.Port}{(backEnd.Filters.Endpoint is { } own ? $" | sieve {own.Host}:{own.Port}" : "")}");
            output.WriteLine($"  redirect address to register: {hosting.PublicUrl}auth/oauth/{backEnd.Id}/callback");
        }
        else
        {
            output.WriteLine("Back end: none, development preview");
        }

        foreach (var server in options.LinkableServers)
        {
            output.WriteLine($"Accounts can be added of {server.Id} [{server.DisplayName}]");
            output.WriteLine($"  imap {server.Imap.Endpoint.Host}:{server.Imap.Endpoint.Port} | smtp {server.Smtp.Host}:{server.Smtp.Port} ({server.Smtp.Security})"
                + $" | {(server.Filters.Endpoint is { } sieve ? $"sieve {sieve.Host}:{sieve.Port}" : "no rules")} | {(server.Dav is { } dav ? $"dav {dav.BaseUrl}" : server.Graph is { } graph ? $"graph {graph.BaseUrl} ({string.Join(", ", new[] { graph.Calendars ? "calendars" : null, graph.Contacts ? "contacts" : null, graph.Tasks ? "tasks" : null }.OfType<string>())})" : "no calendars")}");
        }

        foreach (var server in options.LinkableServers.Where(server => server.OAuth is not null))
        {
            output.WriteLine($"  redirect address to register for {server.Id}: {hosting.PublicUrl}auth/link/{server.Id}/callback");
        }

        output.WriteLine($"Version check: {(!options.Updates.IsEnabled ? "off" : options.Updates.Image is { } image ? $"daily at {image}" : "off, because this build names no image")}");
        var insecure = InsecureSwitches(options);
        output.WriteLine($"Insecure settings: {(insecure.Count == 0 ? "none" : string.Join(", ", insecure))}");
        output.WriteLine($"Configuration fingerprint: {Fingerprint(settings)}");
    }

    /// <summary>Every key with its value and source. Of a secret only the file is shown and whether it can be used.</summary>
    public static void WriteSettings(TextWriter output, IEnumerable<EffectiveSetting> settings)
    {
        foreach (var setting in settings.OrderBy(setting => setting.Key, StringComparer.Ordinal))
        {
            var value = setting.Value ?? "(not set)";
            if (setting.Value is not null && IsSecretFile(setting.Key))
            {
                var length = SecretReader.TryRead(new(setting.Key, setting.Value))?.Length;
                value = $"*** {setting.Value} ({(length is null ? "not readable" : $"readable, {length} characters")})";
            }

            output.WriteLine($"{setting.Key} = {value}  [{setting.Source ?? "default"}]");
        }
    }

    public static void WriteResult(TextWriter output, int errors, int warnings, bool isAccepted) => output.WriteLine(
        $"Result: {Count(errors, "error")}, {Count(warnings, "warning")}."
        + (isAccepted ? "" : $" cowlook does not start (exit code {ExitCodes.InvalidConfiguration})."));

    public static IReadOnlyList<string> InsecureSwitches(CowlookOptions options) =>
    [
        .. options.Security.AllowInsecureCookies ? ["Security:AllowInsecureCookies"] : Array.Empty<string>(),
        .. options.Security.ReportOnlyContentPolicy ? ["Security:Csp:ReportOnly"] : Array.Empty<string>(),
        .. options.BackEnd?.Identities.AllowUnenforcedSenders == true ? ["Identities:WhenServerDoesNotEnforce"] : Array.Empty<string>(),
        .. options.LinkableServers.Where(server => server.Identities.AllowUnenforcedSenders).Select(server => $"BackEnds:{server.Id}:Identities:WhenServerDoesNotEnforce"),
        .. options.LinkableServers.Where(server => server.Imap.Endpoint.Security == TransportSecurity.None || server.Smtp.Security == TransportSecurity.None).Select(server => $"BackEnds:{server.Id}:Security")
    ];

    /// <summary>Tells whether two installations, or two starts, have the same settings.</summary>
    public static string Fingerprint(IEnumerable<EffectiveSetting> settings)
    {
        var text = string.Join('\n', settings.OrderBy(setting => setting.Key, StringComparer.OrdinalIgnoreCase)
            .Select(setting => $"{setting.Key.ToUpperInvariant()}={setting.Value}"));
        return $"sha256:{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..16]}";
    }

    private static bool IsSecretFile(string key) => key.EndsWith("File", StringComparison.Ordinal)
        && !key.EndsWith(":TrustAnchorFile", StringComparison.Ordinal) && !key.EndsWith(":CertificateFile", StringComparison.Ordinal);

    private static string Count(int number, string noun) => $"{number} {noun}{(number == 1 ? "" : "s")}";
}
