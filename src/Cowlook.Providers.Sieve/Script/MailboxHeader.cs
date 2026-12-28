using System.Text;
using Cowlook.Core.Rules;

namespace Cowlook.Providers.Sieve.Script;

/// <summary>Writes a name and an address the way a From header needs them.</summary>
internal static class MailboxHeader
{
    // "=?utf-8?B?" and "?=" leave 63 of the 75 characters an encoded word may have (RFC 2047), and base64 comes in fours.
    private const int MaxBytesPerWord = 45;

    public static string Format(ReplySender sender)
    {
        if (string.IsNullOrWhiteSpace(sender.Name))
        {
            return sender.Address;
        }

        // Pigeonhole encodes a quoted name together with its quotes, which leaves a broken header (observed with 0.5.21).
        // So names that need an encoding are encoded here, and the server only sees ASCII.
        var name = Ascii.IsValid(sender.Name) && !sender.Name.Contains("=?", StringComparison.Ordinal)
            ? "\"" + sender.Name.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal) + "\""
            : Encode(sender.Name);
        return $"{name} <{sender.Address}>";
    }

    private static string Encode(string name)
    {
        var words = new List<string>();
        var bytes = new List<byte>();
        Span<byte> buffer = stackalloc byte[4];
        foreach (var rune in name.EnumerateRunes())
        {
            var length = rune.EncodeToUtf8(buffer);
            if (bytes.Count + length > MaxBytesPerWord)
            {
                words.Add(Word(bytes));
                bytes.Clear();
            }

            bytes.AddRange(buffer[..length]);
        }

        words.Add(Word(bytes));
        return string.Join(' ', words);
    }

    private static string Word(List<byte> bytes) => $"=?utf-8?B?{Convert.ToBase64String([.. bytes])}?=";
}
