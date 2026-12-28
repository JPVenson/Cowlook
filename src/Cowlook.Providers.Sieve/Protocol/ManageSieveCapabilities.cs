using System.Globalization;

namespace Cowlook.Providers.Sieve.Protocol;

/// <summary>What the server announced last: in its greeting, after STARTTLS, or after the login.</summary>
internal sealed record ManageSieveCapabilities
{
    public static ManageSieveCapabilities None { get; } = new();

    public string? Implementation { get; init; }

    /// <summary>Names of the filter extensions, as they are used in <c>require</c>.</summary>
    public IReadOnlySet<string> Extensions { get; init; } = new HashSet<string>();

    public IReadOnlySet<string> SaslMechanisms { get; init; } = new HashSet<string>();

    public bool StartTls { get; init; }

    public int? MaxRedirects { get; init; }

    /// <summary>The version that brings CHECKSCRIPT and RENAMESCRIPT.</summary>
    public string? Version { get; init; }

    public bool SupportsCheckScript => Version is not null;

    public static ManageSieveCapabilities Parse(ManageSieveResponse response)
    {
        var result = new ManageSieveCapabilities();
        foreach (var line in response.Lines)
        {
            var value = line.Count > 1 ? ManageSieveResponse.Decode(line[1]) : "";
            result = ManageSieveResponse.Decode(line[0]).ToUpperInvariant() switch
            {
                "IMPLEMENTATION" => result with { Implementation = value },
                "SIEVE" => result with { Extensions = Words(value, StringComparer.Ordinal) },
                "SASL" => result with { SaslMechanisms = Words(value, StringComparer.OrdinalIgnoreCase) },
                "STARTTLS" => result with { StartTls = true },
                "VERSION" => result with { Version = value },
                "MAXREDIRECTS" when int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) =>
                    result with { MaxRedirects = number },
                _ => result
            };
        }

        return result;
    }

    private static HashSet<string> Words(string text, StringComparer comparer) =>
        text.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet(comparer);
}
