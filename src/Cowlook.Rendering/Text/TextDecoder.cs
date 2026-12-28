using System.Text;
using System.Text.RegularExpressions;

namespace Cowlook.Rendering.Text;

/// <summary>
/// Turns the bytes of a body part into text (10-security, 3.3, P1): the declared charset, then a byte order mark, then what an
/// HTML document says about itself, then UTF-8, then Windows-1252. It never fails.
/// </summary>
internal static partial class TextDecoder
{
    private const int PrescanLength = 1_024;

    private static readonly Encoding Windows1252 = GetCodePage(1252);

    public static string Decode(ReadOnlySpan<byte> content, string? charset, bool isHtml)
    {
        var encoding = FindEncoding(charset) ?? ReadByteOrderMark(content) ?? (isHtml ? Prescan(content) : null);
        var text = encoding is null ? Guess(content) : encoding.GetString(content);
        return Clean(text);
    }

    /// <summary>
    /// Null for a charset that is unknown, and for US-ASCII: a part that declares it and has other bytes is wrong, so its
    /// content decides. UTF-7 is unknown on purpose, because it hides markup.
    /// </summary>
    internal static Encoding? FindEncoding(string? charset)
    {
        var name = charset?.Trim().Trim('"', '\'').ToLowerInvariant();
        switch (name)
        {
            case null or "" or "us-ascii" or "ascii" or "ansi_x3.4-1968" or "7bit" or "8bit" or "unknown-8bit" or "default":
            case "utf-7" or "unicode-1-1-utf-7":
                return null;
            case "utf8" or "unicode-1-1-utf-8":
                return Encoding.UTF8;

            // What browsers do as well: the larger sets contain the smaller ones, and senders mix them up.
            case "iso-8859-1" or "latin1" or "l1" or "iso8859-1" or "iso_8859-1" or "cp1252" or "windows1252":
                return Windows1252;
            case "gb2312" or "gbk" or "x-gbk" or "cp936":
                return GetCodePage(54936);
            case "ks_c_5601-1987" or "ksc5601" or "euc-kr":
                return GetCodePage(949);
            case "cp932" or "ms932" or "windows-31j" or "x-sjis":
                return GetCodePage(932);
        }

        try
        {
            var encoding = CodePagesEncodingProvider.Instance.GetEncoding(name) ?? Encoding.GetEncoding(name);
            return encoding.CodePage == 65000 ? null : encoding;
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    private static Encoding GetCodePage(int number) =>
        CodePagesEncodingProvider.Instance.GetEncoding(number) ?? Encoding.GetEncoding(number);

    private static Encoding? ReadByteOrderMark(ReadOnlySpan<byte> content) =>
        content.StartsWith(Encoding.UTF8.Preamble) ? Encoding.UTF8
        : content.StartsWith(Encoding.Unicode.Preamble) ? Encoding.Unicode
        : content.StartsWith(Encoding.BigEndianUnicode.Preamble) ? Encoding.BigEndianUnicode
        : null;

    /// <summary>Looks for a meta element at the start. A document found like this is not in UTF-16, whatever it says.</summary>
    private static Encoding? Prescan(ReadOnlySpan<byte> content)
    {
        var start = Encoding.Latin1.GetString(content[..Math.Min(content.Length, PrescanLength)]);
        var match = MetaCharset().Match(start);
        var encoding = match.Success ? FindEncoding(match.Groups[1].Value) : null;
        return encoding is UnicodeEncoding or UTF32Encoding ? null : encoding;
    }

    /// <summary>UTF-8 if the content is valid, Windows-1252 otherwise. The end may be cut inside a character.</summary>
    private static string Guess(ReadOnlySpan<byte> content)
    {
        var decoder = Encoding.UTF8.GetDecoder();
        decoder.Fallback = DecoderFallback.ExceptionFallback;
        try
        {
            var buffer = new char[Encoding.UTF8.GetMaxCharCount(content.Length)];
            decoder.Convert(content, buffer, flush: false, out _, out var length, out _);
            var text = new string(buffer, 0, length);

            // Without another character as evidence, a lone byte at the end is a letter of Windows-1252.
            return HasRest(decoder) && text.All(char.IsAscii) ? Windows1252.GetString(content) : text;
        }
        catch (DecoderFallbackException)
        {
            return Windows1252.GetString(content);
        }
    }

    private static bool HasRest(Decoder decoder)
    {
        try
        {
            decoder.GetCharCount([], flush: true);
            return false;
        }
        catch (DecoderFallbackException)
        {
            return true;
        }
    }

    /// <summary>Removes a byte order mark and every control character except tab, line feed, carriage return and form feed.</summary>
    private static string Clean(string text)
    {
        var start = text.StartsWith('\uFEFF') ? 1 : 0;
        return start == 0 && !text.Any(IsUnwanted) ? text : string.Concat(text.Skip(start).Where(c => !IsUnwanted(c)));
    }

    private static bool IsUnwanted(char c) => c < ' ' && c is not ('\t' or '\n' or '\r' or '\f');

    [GeneratedRegex("""<meta[^>]{0,200}?charset\s*=\s*["']?\s*([a-z0-9_:.-]{2,40})""",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex MetaCharset();
}
