using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Cowlook.Core.Rules;

namespace Cowlook.Providers.Sieve.Script;

/// <summary>
/// Reads the model block of cowlook's script. It never interprets Sieve code (D-109): whether the code matches the model is
/// decided by generating it again.
/// </summary>
internal static class ScriptReader
{
    public const int MaxBytes = 2 * 1024 * 1024;

    public static string RevisionOf(ReadOnlySpan<byte> script) => "sha256:" + Convert.ToHexStringLower(SHA256.HashData(script));

    /// <param name="writtenRevision">
    /// Revision after cowlook's last write. It vouches for a script of an older generator, which would be written differently today.
    /// </param>
    public static ReadScript Read(ReadOnlyMemory<byte> script, string? writtenRevision = null)
    {
        if (script.Length > MaxBytes)
        {
            return new(Model: null, IsGenuine: false);
        }

        try
        {
            var (model, version) = ReadBlock(Encoding.UTF8.GetString(script.Span));
            if (model is null)
            {
                return new(Model: null, IsGenuine: false);
            }

            // Generating also proves that the block contains nothing but usable values.
            var generated = SieveGenerator.Generate(model);
            var isGenuine = version <= SieveGenerator.Version
                && (script.Span.SequenceEqual(generated.Content) || RevisionOf(script.Span) == writtenRevision);
            return new(model, isGenuine);
        }
        catch (Exception exception) when (exception is InvalidModelException or JsonException or NotSupportedException
            or InvalidOperationException or FormatException or ArgumentException)
        {
            return new(Model: null, IsGenuine: false);
        }
    }

    private static (ScriptModel? Model, int Version) ReadBlock(string text)
    {
        var json = ScriptJson.Context;
        var lines = BlockLines(text);
        if (lines is null)
        {
            return default;
        }

        var model = new ScriptModel
        {
            Guard = Find(lines, "guard", json.SpamGuard),
            Own = Find(lines, "own", json.OwnAddresses) ?? throw Missing("own"),
            Folders = Find(lines, "folders", json.ScriptFolders) ?? throw Missing("folders"),
            Reply = Find(lines, "autoReply", json.ScriptReply) ?? throw Missing("autoReply"),
            Forwarding = Find(lines, "forwarding", json.MailForwarding) ?? throw Missing("forwarding"),
            Previous = Find(lines, "previous", json.ScriptPrevious),
            Rules = [.. lines.Where(line => line.Key == "rule").Take(FilterLimits.MaxRules + 1).Select(line => Parse(line.Json, json.MailRule))]
        };
        return (model, (Find(lines, "script", json.ScriptHeader) ?? throw Missing("script")).Version);
    }

    private static List<(string Key, string Json)>? BlockLines(string text)
    {
        var start = text.StartsWith(SieveGenerator.BlockStart, StringComparison.Ordinal)
            ? 0
            : text.IndexOf("\n" + SieveGenerator.BlockStart, StringComparison.Ordinal) + 1;
        if (start == 0 && !text.StartsWith(SieveGenerator.BlockStart, StringComparison.Ordinal))
        {
            return null;
        }

        var lines = new List<(string, string)>();
        foreach (var range in text.AsSpan(start).Split('\n'))
        {
            var line = text.AsSpan(start)[range].TrimEnd('\r');
            if (line.StartsWith(SieveGenerator.BlockEnd, StringComparison.Ordinal))
            {
                return lines;
            }

            if (!line.StartsWith(SieveGenerator.LinePrefix, StringComparison.Ordinal))
            {
                return null;
            }

            var entry = line[SieveGenerator.LinePrefix.Length..];
            var space = entry.IndexOf(' ');
            if (space < 1)
            {
                return null;
            }

            lines.Add((entry[..space].ToString(), entry[(space + 1)..].ToString()));
        }

        return null;
    }

    private static T? Find<T>(List<(string Key, string Json)> lines, string key, JsonTypeInfo<T> type) where T : class
    {
        var found = lines.Where(line => line.Key == key).Take(2).ToArray();
        return found.Length switch
        {
            0 => null,
            1 => Parse(found[0].Json, type),
            _ => throw new InvalidModelException($"The line '{key}' appears twice.")
        };
    }

    private static T Parse<T>(string json, JsonTypeInfo<T> type) where T : class =>
        JsonSerializer.Deserialize(json, type) ?? throw new InvalidModelException("A line contains nothing.");

    private static InvalidModelException Missing(string key) => new($"The line '{key}' is missing.");
}
