using System.Text;

namespace Cowlook.Providers.Dav.Text;

/// <summary>Escaping, folding and decoding of iCalendar (RFC 5545) and vCard (RFC 2426, RFC 6350).</summary>
internal static class ContentText
{
    private const int MaxOctets = 75;

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    public static string Escape(string text)
    {
        var result = new StringBuilder(text.Length + 8);
        foreach (var character in text.ReplaceLineEndings("\n"))
        {
            _ = character switch
            {
                '\\' => result.Append("\\\\"),
                ';' => result.Append("\\;"),
                ',' => result.Append("\\,"),
                '\n' => result.Append("\\n"),
                _ when char.IsControl(character) && character != '\t' => result,
                _ => result.Append(character)
            };
        }

        return result.ToString();
    }

    public static string Unescape(string value)
    {
        if (!value.Contains('\\', StringComparison.Ordinal))
        {
            return value;
        }

        var result = new StringBuilder(value.Length);
        for (var index = 0; index < value.Length; index++)
        {
            if (value[index] != '\\' || index + 1 == value.Length)
            {
                result.Append(value[index]);
                continue;
            }

            index++;
            result.Append(value[index] is 'n' or 'N' ? '\n' : value[index]);
        }

        return result.ToString();
    }

    /// <summary>Splits at a separator that is not escaped. The parts stay escaped.</summary>
    public static List<string> Split(string value, char separator)
    {
        var parts = new List<string>();
        var start = 0;
        for (var index = 0; index < value.Length; index++)
        {
            if (value[index] == '\\')
            {
                index++;
            }
            else if (value[index] == separator)
            {
                parts.Add(value[start..index]);
                start = index + 1;
            }
        }

        parts.Add(value[start..]);
        return parts;
    }

    /// <summary>Folds at 75 octets and never inside a character.</summary>
    public static string Fold(string line)
    {
        if (Encoding.UTF8.GetByteCount(line) <= MaxOctets)
        {
            return line;
        }

        var result = new StringBuilder(line.Length + line.Length / 24);
        var octets = 0;
        foreach (var rune in line.EnumerateRunes())
        {
            if (octets + rune.Utf8SequenceLength > MaxOctets)
            {
                result.Append("\r\n ");
                octets = 1;
            }

            result.Append(rune);
            octets += rune.Utf8SequenceLength;
        }

        return result.ToString();
    }

    /// <summary>
    /// Decodes the bytes of a resource. Some programs fold in the middle of a character; that fold is removed, because the
    /// text could not be read otherwise. Text in another encoding is read as Latin-1.
    /// </summary>
    public static string Decode(ReadOnlySpan<byte> bytes)
    {
        if (bytes.StartsWith("\uFEFF"u8))
        {
            bytes = bytes[3..];
        }

        return TryDecode(bytes) ?? TryDecode(JoinSplitCharacters(bytes)) ?? Encoding.Latin1.GetString(bytes);
    }

    private static string? TryDecode(ReadOnlySpan<byte> bytes)
    {
        try
        {
            return StrictUtf8.GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            return null;
        }
    }

    private static byte[] JoinSplitCharacters(ReadOnlySpan<byte> bytes)
    {
        var result = new List<byte>(bytes.Length);
        for (var index = 0; index < bytes.Length; index++)
        {
            var fold = bytes[index..] switch
            {
                [(byte)'\r', (byte)'\n', (byte)' ' or (byte)'\t', >= 0x80 and < 0xC0, ..] => 3,
                [(byte)'\n', (byte)' ' or (byte)'\t', >= 0x80 and < 0xC0, ..] => 2,
                _ => 0
            };
            if (fold > 0 && result.Count > 0 && result[^1] >= 0x80)
            {
                index += fold - 1;
            }
            else
            {
                result.Add(bytes[index]);
            }
        }

        return [.. result];
    }
}
