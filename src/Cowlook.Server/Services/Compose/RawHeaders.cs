using System.Text;

namespace Cowlook.Server.Services.Compose;

/// <summary>Reads single header fields of a raw message.</summary>
internal static class RawHeaders
{
    private const int MaxLength = 256 * 1024;

    /// <returns>The first value of each field, by its name in lower case.</returns>
    public static async Task<IReadOnlyDictionary<string, string>> ReadAsync(Stream message, CancellationToken cancellationToken)
    {
        var buffer = new byte[MaxLength];
        var length = await message.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, cancellationToken);
        message.Position = 0;
        var text = Encoding.Latin1.GetString(buffer, 0, length).Replace("\r\n", "\n", StringComparison.Ordinal);
        var end = text.IndexOf("\n\n", StringComparison.Ordinal);
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in (end < 0 ? text : text[..end]).Replace("\n ", " ", StringComparison.Ordinal).Replace("\n\t", " ", StringComparison.Ordinal).Split('\n'))
        {
            if (line.IndexOf(':', StringComparison.Ordinal) is > 0 and var colon)
            {
                result.TryAdd(line[..colon].Trim(), line[(colon + 1)..].Trim());
            }
        }

        return result;
    }
}
