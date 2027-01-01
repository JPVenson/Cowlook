using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using Cowlook.Core.Configuration;
using Cowlook.Core.Rules;
using Microsoft.Extensions.Configuration.EnvironmentVariables;
using Microsoft.Extensions.Configuration.Json;

namespace Cowlook.Server.Configuration;

/// <summary>
/// Reads typed values and collects what is wrong with them. Every key that is read becomes a known key, so there is
/// no second list of them; whatever is left in the configuration afterwards is unknown.
/// </summary>
internal sealed partial class ConfigurationReader(IConfigurationRoot configuration, ICollection<ConfigurationFinding> findings)
{
    public const string Root = "Cowlook";
    private const string DockersWordForTheHost = "host-gateway";

    private readonly Dictionary<string, bool> _known = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Every known key with its effective value and where it came from.</summary>
    public List<EffectiveSetting> Settings { get; } = [];

    /// <summary>Known keys, and whether each is a list.</summary>
    public IReadOnlyDictionary<string, bool> KnownKeys => _known;

    public string? Text(string key, string? fallback, int maxLength = 256, bool isRequired = false)
    {
        if (Find(key) is not { } found)
        {
            if (fallback is null && isRequired)
            {
                Report("CFG203", key, "a value is required");
            }

            return Use(key, fallback);
        }

        if (found.Value.Trim().Length == 0 || found.Value.Length > maxLength)
        {
            Report("CFG204", key, $"must have 1 to {maxLength} characters");
        }

        return Use(key, found.Value.Trim(), found.Source);
    }

    /// <summary>Reads a value and lets <paramref name="parse"/> say what is wrong with it.</summary>
    public T Value<T>(string key, T fallback, string? fallbackText, Func<string, (T? Value, string? Error)> parse, string code = "CFG202")
    {
        if (Find(key) is not { } found)
        {
            Use(key, fallbackText);
            return fallback;
        }

        var (value, error) = parse(found.Value.Trim());
        Use(key, found.Value.Trim(), found.Source);
        if (error is null)
        {
            return value!;
        }

        Report(code, key, error);
        return fallback;
    }

    public bool Boolean(string key, bool fallback) => Value(key, fallback, fallback ? "true" : "false", text =>
        bool.TryParse(text, out var value) ? (value, null) : (fallback, "must be true or false"));

    public string Choice(string key, string fallback, params string[] choices) => Value(key, fallback, fallback, text =>
        choices.FirstOrDefault(choice => choice.Equals(text, StringComparison.OrdinalIgnoreCase)) is { } choice
            ? (choice, null) : (null, $"must be one of {string.Join(", ", choices)}"), "CFG204")!;

    public int Integer(string key, int fallback, int minimum, int maximum) => (int)Number(key, fallback, $"{fallback}",
        text => long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : null,
        "must be a whole number", minimum, maximum, value => $"{value}");

    public long Size(string key, string fallback, string minimum, string maximum) => Number(key, ParseSize(fallback)!.Value, fallback,
        ParseSize, "must be a number of bytes, or a number followed by KiB, MiB or GiB",
        ParseSize(minimum)!.Value, ParseSize(maximum)!.Value, value => value == ParseSize(minimum) ? minimum : maximum);

    public TimeSpan Duration(string key, TimeSpan fallback, TimeSpan minimum, TimeSpan maximum) =>
        TimeSpan.FromTicks(Number(key, fallback.Ticks, Format(fallback.Ticks),
            text => TimeSpan.TryParseExact(text, "c", CultureInfo.InvariantCulture, out var value) ? value.Ticks : null,
            "must be a duration such as 00:10:00 or 30.00:00:00", minimum.Ticks, maximum.Ticks, Format));

    public Uri? Url(string key, Uri? fallback, bool isRequired = false)
    {
        if (isRequired && Find(key) is null)
        {
            Report("CFG203", key, "a value is required");
        }

        return Value(key, fallback, fallback?.AbsoluteUri, ParseWebAddress);
    }

    public string? Host(string key, string? fallback, bool isRequired = false, bool allowAddress = true)
    {
        if (isRequired && Find(key) is null)
        {
            Report("CFG203", key, "a value is required");
        }

        return Value(key, fallback, fallback, text => Uri.CheckHostName(text) switch
        {
            _ when text.Equals(DockersWordForTheHost, StringComparison.OrdinalIgnoreCase) => ((string?)null, "is a word only Docker knows, for MAILCOW_ADDRESS in .env. Here belongs the name of the server"),
            UriHostNameType.Dns => (text.ToLowerInvariant(), null),
            UriHostNameType.IPv4 or UriHostNameType.IPv6 when allowAddress => (text, null),
            _ => ((string?)null, allowAddress ? "must be a host name or an address" : "must be a host name")
        });
    }

    public ImageReference? Image(string key, ImageReference? fallback) => Value(key, fallback, fallback?.ToString(), text =>
        ImageReference.TryParse(text, out var image) ? (image, null) : ((ImageReference?)null, "must be an image without a tag, such as ghcr.io/owner/cowlook"));

    /// <returns>Null if the key is absent. An empty list is a value of its own.</returns>
    public IReadOnlyList<T>? List<T>(string key, Func<string, (T? Value, string? Error)> parse, int? maximum = null, bool allowEmpty = true)
    {
        _known[key] = true;
        var values = new List<T>();
        var items = configuration.GetSection(key).GetChildren().ToArray();
        if (items.Length == 0)
        {
            if (Find(key) is not { } found)
            {
                Settings.Add(new(key, null, null));
                return null;
            }

            if (found.Value.Length != 0)
            {
                Report("CFG202", key, "must be a list");
            }
            else if (!allowEmpty)
            {
                Report("CFG204", key, "must not be empty; leave the key out instead");
            }
        }

        foreach (var item in items)
        {
            var (value, error) = item.Value is null ? (default, "must be a text") : parse(item.Value.Trim());
            if (error is null)
            {
                values.Add(value!);
            }
            else
            {
                Report("CFG202", item.Path, error);
            }
        }

        if (items.Length > maximum)
        {
            Report("CFG204", key, $"must have at most {maximum} entries");
        }

        var sources = configuration.Providers.Where(provider => provider.GetChildKeys([], key).Any()).ToArray();
        if (sources.Length > 1)
        {
            findings.Add(new(IsError: false, "CFG130", key, "the list is put together from several sources", SourceOf(items[^1].Path)));
        }

        Settings.Add(new(key, string.Join(", ", items.Select(item => item.Value)), SourceOf(items.Length == 0 ? key : items[0].Path)));
        return values;
    }

    /// <summary>Reads the path of a secret, and refuses the secret itself under the key without <c>File</c>.</summary>
    public SecretFile? Secret(string key, string? fallback)
    {
        var literal = key[..^"File".Length];
        if (Find(literal) is { } found)
        {
            ReportLiteralSecret(literal, found.Source, $"use {key[(key.LastIndexOf(':') + 1)..]}");
        }

        _known[literal] = false;
        return FilePath(key, fallback) is { } path ? new(key, path) : null;
    }

    public string? FilePath(string key, string? fallback) => Value(key, fallback, fallback, text =>
        Path.IsPathFullyQualified(text) ? (text, null) : ((string?)null, "must be an absolute path"));

    /// <param name="relatedKey">The other key of a relation. It is the culprit if the first one is a default.</param>
    public void Report(string code, string key, string message, string? relatedKey = null) =>
        findings.Add(new(IsError: true, code, key, message, SourceOf(key) ?? (relatedKey is null ? null : SourceOf(relatedKey))));

    public void Warn(string code, string key, string message) =>
        findings.Add(new(IsError: false, code, key, message, SourceOf(key)));

    /// <summary>A secret in the environment is visible to every container of the host's network (D-68).</summary>
    public void ReportLiteralSecret(string key, string source, string remedy)
    {
        Conceal(key);
        findings.Add(new(IsError: true, source.StartsWith(EnvironmentPrefix, StringComparison.Ordinal) ? "CFG411" : "CFG410", key,
            $"a secret must not be written here; {remedy}", source));
    }

    /// <summary>Keeps a value that contains a secret out of everything that is printed.</summary>
    public void Conceal(string key)
    {
        var index = Settings.FindIndex(setting => setting.Key == key);
        if (index >= 0)
        {
            Settings[index] = Settings[index] with { Value = "***" };
        }
    }

    public (string Value, string Source)? Find(string key)
    {
        foreach (var provider in configuration.Providers.Reverse())
        {
            if (provider.TryGet(key, out var value) && value is not null
                && !(value.Length == 0 && configuration.GetSection(key).GetChildren().Any()))
            {
                return (value, Describe(provider, key));
            }
        }

        return null;
    }

    public string? SourceOf(string key) => Find(key)?.Source
        ?? configuration.Providers.Reverse().OfType<InstallationFile>()
            .Select(file => file.FindLine(key) is { } line ? $"{file.Name}:{line}" : null).FirstOrDefault(source => source is not null);

    public static (Uri? Value, string? Error) ParseWebAddress(string text) => Uri.TryCreate(text, UriKind.Absolute, out var url) && url.Scheme is "https" or "http" && url.Host.Length != 0
        ? (url, null) : (null, "must be an absolute web address");

    /// <summary>The address stands on a page everybody can open, so it must not contain a password.</summary>
    public static (Uri? Value, string? Error) ParseSupportAddress(string text) => Uri.TryCreate(text, UriKind.Absolute, out var url)
        && (url.Scheme == Uri.UriSchemeHttps ? url.Host.Length != 0 && url.UserInfo.Length == 0
            : url.Scheme == Uri.UriSchemeMailto && MailAddressPattern().IsMatch($"{url.UserInfo}@{url.Host}"))
        ? (url, null) : (null, "must be an address that begins with https:// or mailto:");

    public static (IPNetwork Value, string? Error) ParseNetwork(string text) =>
        IPNetwork.TryParse(text, out var network) ? (network, null)
        : IPAddress.TryParse(text, out var address) ? (new IPNetwork(address, address.GetAddressBytes().Length * 8), null)
        : (default, "must be an IP address or a network such as 172.30.0.0/24");

    public static (string? Value, string? Error) ParseAddress(string text) =>
        MailAddressPattern().IsMatch(text) ? (text.ToLowerInvariant(), null) : (null, "must be a mail address");

    public static (string? Value, string? Error) ParseAddressOrDomain(string text) =>
        MailAddressPattern().IsMatch(text) || DomainPattern().IsMatch(text)
            ? (text.ToLowerInvariant(), null)
            : (null, "must be a mail address, a domain, or *. followed by a domain");

    public static (string? Value, string? Error) ParseDomain(string text) =>
        MailAddressSyntax.TryNormalizeDomain(text, out var domain) ? (domain, null) : (null, "must be a domain");

    private const string EnvironmentPrefix = "environment variable ";

    private static string Describe(IConfigurationProvider provider, string key) => provider switch
    {
        InstallationFile file => $"{file.Name}:{file.FindLine(key)}",
        JsonConfigurationProvider json => json.Source.Path ?? "settings file",
        EnvironmentVariablesConfigurationProvider => $"{EnvironmentPrefix}{key.Replace(":", "__", StringComparison.Ordinal)}",
        _ => "command line"
    };

    private long Number(string key, long fallback, string fallbackText, Func<string, long?> parse, string error,
        long minimum, long maximum, Func<long, string> format)
    {
        var value = Value(key, (long?)fallback, fallbackText, text => parse(text) is { } number ? (number, null) : (null, error))!.Value;
        if (value < minimum || value > maximum)
        {
            Report("CFG204", key, $"must be between {format(minimum)} and {format(maximum)}");
            return fallback;
        }

        return value;
    }

    private string? Use(string key, string? value, string? source = null)
    {
        _known[key] = false;
        Settings.Add(new(key, value, source));
        return value;
    }

    private static string Format(long ticks) => TimeSpan.FromTicks(ticks).ToString("c", CultureInfo.InvariantCulture);

    private static long? ParseSize(string text)
    {
        var match = SizePattern().Match(text);
        if (!match.Success || !long.TryParse(match.Groups[1].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            || number > long.MaxValue >> 30)
        {
            return null;
        }

        return match.Groups[2].Value switch { "KiB" => number << 10, "MiB" => number << 20, "GiB" => number << 30, _ => number };
    }

    [GeneratedRegex(@"^(\d+) ?(KiB|MiB|GiB)?$")]
    private static partial Regex SizePattern();

    [GeneratedRegex(@"^[^\s@*""<>]+@(?:[a-z0-9](?:[a-z0-9-]*[a-z0-9])?\.)*[a-z0-9](?:[a-z0-9-]*[a-z0-9])?$", RegexOptions.IgnoreCase)]
    private static partial Regex MailAddressPattern();

    [GeneratedRegex(@"^(?:\*\.)?(?:[a-z0-9](?:[a-z0-9-]*[a-z0-9])?\.)+[a-z0-9](?:[a-z0-9-]*[a-z0-9])?$", RegexOptions.IgnoreCase)]
    private static partial Regex DomainPattern();
}
