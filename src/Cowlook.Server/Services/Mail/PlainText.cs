using System.Text;

namespace Cowlook.Server.Services.Mail;

/// <summary>Text of strangers whose encoding nobody has named.</summary>
internal static class PlainText
{
    private static readonly UTF8Encoding Strict = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>Files that people read as they are, although many programs send them without saying that they are text.</summary>
    private static readonly HashSet<string> Extensions = new(
        [".txt", ".log", ".csv", ".tsv", ".md", ".json", ".xml", ".yml", ".yaml", ".ini", ".conf", ".cfg", ".toml", ".ics", ".vcf", ".patch", ".diff", ".sql", ".asc"], StringComparer.OrdinalIgnoreCase);

    public static bool IsText(string mediaType, string name) =>
        (mediaType.StartsWith("text/", StringComparison.OrdinalIgnoreCase) && !mediaType.Equals("text/html", StringComparison.OrdinalIgnoreCase))
        || mediaType.Equals("application/json", StringComparison.OrdinalIgnoreCase)
        || (mediaType.ToLowerInvariant() is "application/octet-stream" or "application/xml" && Extensions.Contains(Path.GetExtension(name)));

    /// <summary>A zero stands in no text, except in one of two bytes for each character, which says so at its beginning.</summary>
    public static bool IsBinary(ReadOnlySpan<byte> bytes) => !HasWideMark(bytes) && bytes.Contains((byte)0);

    /// <summary>UTF-8 if it can be that, otherwise the encoding of old mail in Western Europe. The end may be cut in the middle of a character.</summary>
    public static string Decode(ReadOnlySpan<byte> bytes)
    {
        if (HasWideMark(bytes))
        {
            return (bytes[0] == 0xff ? Encoding.Unicode : Encoding.BigEndianUnicode).GetString(bytes[2..]);
        }

        bytes = bytes.StartsWith("\uFEFF"u8) ? bytes[3..] : bytes;
        try
        {
            var characters = new char[Strict.GetMaxCharCount(bytes.Length)];
            Strict.GetDecoder().Convert(bytes, characters, flush: false, out _, out var length, out _);
            return new(characters, 0, length);
        }
        catch (DecoderFallbackException)
        {
            return Encoding.Latin1.GetString(bytes);
        }
    }

    private static bool HasWideMark(ReadOnlySpan<byte> bytes) => bytes is [0xff, 0xfe, ..] or [0xfe, 0xff, ..];
}
