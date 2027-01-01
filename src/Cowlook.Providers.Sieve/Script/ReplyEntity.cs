using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Cowlook.Providers.Sieve.Script;

/// <summary>
/// The MIME entity of a formatted reply, for <c>vacation :mime</c> (RFC 5230, 4.5): the text and the same as HTML. cowlook writes it itself,
/// because the same model has to give the same bytes in every version.
/// </summary>
internal static class ReplyEntity
{
    private const int MaxLineLength = 76;
    private const string PageStart = "<!DOCTYPE html>\n<html><head><meta http-equiv=\"Content-Type\" content=\"text/html; charset=utf-8\"></head><body>\n";
    private const string PageEnd = "\n</body></html>";

    /// <returns>Lines of printable ASCII that end with <c>\n</c>. None begins with a dot, and none contains the start of a variable.</returns>
    public static string Format(string text, string html)
    {
        var (plain, page) = (Encode(text), Encode(PageStart + html + PageEnd));

        // "=" only comes before two digits or a line end in quoted-printable, so no text can contain "=_" (RFC 2045, 6.7).
        var boundary = "=_cowlook_" + Convert.ToHexStringLower(SHA256.HashData(Encoding.ASCII.GetBytes(plain + page)))[..16];
        return $"Content-Type: multipart/alternative; boundary=\"{boundary}\"\n\n"
            + $"--{boundary}\n{Part("plain", plain)}--{boundary}\n{Part("html", page)}--{boundary}--";
    }

    private static string Part(string type, string content) =>
        $"Content-Type: text/{type}; charset=utf-8\nContent-Transfer-Encoding: quoted-printable\n\n{content}\n";

    /// <summary>Quoted-printable. Beyond what it asks for, "$" and a dot at the beginning of a line are encoded, which mean something in Sieve.</summary>
    private static string Encode(string text)
    {
        var result = new StringBuilder(text.Length + (text.Length / 8));
        var length = 0;
        var bytes = Encoding.UTF8.GetBytes(text);
        for (var index = 0; index < bytes.Length; index++)
        {
            var value = bytes[index];
            if (value == '\n')
            {
                result.Append('\n');
                length = 0;
                continue;
            }

            var endsLine = index + 1 == bytes.Length || bytes[index + 1] == '\n';
            var isPlain = value switch
            {
                (byte)'=' or (byte)'$' => false,
                (byte)' ' or (byte)'\t' => !endsLine,
                (byte)'.' => length > 0,
                _ => value is > (byte)' ' and < 0x7f
            };

            // One column stays free for the "=" of a line that goes on.
            var size = isPlain ? 1 : 3;
            if (length + size > MaxLineLength - (endsLine ? 0 : 1))
            {
                result.Append("=\n");
                length = 0;
                isPlain &= value != '.';
                size = isPlain ? 1 : 3;
            }

            if (isPlain)
            {
                result.Append((char)value);
            }
            else
            {
                result.Append(CultureInfo.InvariantCulture, $"={value:X2}");
            }

            length += size;
        }

        return result.ToString();
    }
}
