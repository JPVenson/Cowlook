using System.Text;
using Cowlook.Server.Services.Mail;

namespace Cowlook.Server.Services.Compose;

/// <summary>Reads single header fields of a raw message.</summary>
internal static class RawHeaders
{
    private const int MaxLength = 256 * 1024;

    /// <returns>The first value of each field, by its name in lower case.</returns>
    public static async Task<IReadOnlyDictionary<string, string>> ReadAsync(Stream message, CancellationToken cancellationToken) =>
        Parse(Encoding.Latin1.GetString(await ReadBytesAsync(message, cancellationToken)));

    /// <summary>The header as it is written, without the empty line that ends it.</summary>
    public static async Task<string> ReadTextAsync(Stream message, CancellationToken cancellationToken) =>
        PlainText.Decode(await ReadBytesAsync(message, cancellationToken)).ReplaceLineEndings("\n").TrimEnd();

    private static async Task<byte[]> ReadBytesAsync(Stream message, CancellationToken cancellationToken)
    {
        var buffer = new byte[MaxLength];
        var length = await message.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, cancellationToken);
        message.Position = 0;
        var bytes = buffer.AsSpan(0, length);
        var end = (bytes.IndexOf("\r\n\r\n"u8), bytes.IndexOf("\n\n"u8)) switch { ( < 0, var other) => other, (var one, < 0) => one, var (one, other) => Math.Min(one, other) };
        return (end < 0 ? bytes : bytes[..end]).ToArray();
    }

    private static Dictionary<string, string> Parse(string text)
    {
        text = text.Replace("\r\n", "\n", StringComparison.Ordinal);
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in text.Replace("\n ", " ", StringComparison.Ordinal).Replace("\n\t", " ", StringComparison.Ordinal).Split('\n'))
        {
            if (line.IndexOf(':', StringComparison.Ordinal) is > 0 and var colon)
            {
                result.TryAdd(line[..colon].Trim(), line[(colon + 1)..].Trim());
            }
        }

        return result;
    }
}
