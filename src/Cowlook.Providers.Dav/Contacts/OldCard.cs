using System.Globalization;
using System.Text;
using Cowlook.Providers.Dav.Text;

namespace Cowlook.Providers.Dav.Contacts;

/// <summary>
/// vCard 2.1, which phones still export. Its types have no name, its text is in quoted-printable with lines that end in an equals sign,
/// and only the semicolon has a meaning in a value.
/// </summary>
internal static class OldCard
{
    private static readonly string[] Structured = ["N", "ADR", "ORG"];
    private static readonly string[] Encodings = ["QUOTED-PRINTABLE", "BASE64", "7BIT", "8BIT"];

    public static bool IsOne(ContentComponent card) => card.Find("VERSION")?.Value.Trim() == "2.1";

    /// <summary>Puts the lines of quoted-printable text together, because no other version continues a line like this.</summary>
    public static string JoinLines(string text)
    {
        if (!text.Contains("QUOTED-PRINTABLE", StringComparison.OrdinalIgnoreCase))
        {
            return text;
        }

        var result = new StringBuilder(text.Length);
        var continues = false;
        foreach (var line in text.EnumerateLines())
        {
            var isEncoded = continues || (line.IndexOf(':') is > 0 and var colon && line[..colon].Contains("QUOTED-PRINTABLE", StringComparison.OrdinalIgnoreCase));
            continues = isEncoded && line.EndsWith("=");
            result.Append(continues ? line[..^1] : line).Append(continues ? "" : "\r\n");
        }

        return result.ToString();
    }

    /// <summary>Writes the same card as version 3.0.</summary>
    public static ContentComponent Translate(ContentComponent card)
    {
        var result = new ContentComponent("VCARD");
        foreach (var line in card.Lines.Where(line => line.IsReadable))
        {
            result.Add(line.Name == "VERSION" ? ContentLine.Create("VERSION", "3.0") : Translate(line));
        }

        return result;
    }

    private static ContentLine Translate(ContentLine line)
    {
        // An encoding can stand alone like a type, and is read as one then.
        var types = line.ParameterValues("TYPE").Select(type => type.ToUpperInvariant()).ToList();
        var encoding = line.Parameter("ENCODING")?.ToUpperInvariant() ?? types.Find(type => Encodings.Contains(type));
        types.RemoveAll(type => Encodings.Contains(type));
        ContentLine translated;
        if (encoding is "BASE64" or "B")
        {
            translated = ContentLine.Create(line.Name, string.Concat(line.Value.Where(sign => !char.IsWhiteSpace(sign))), ContentParameter.Create("ENCODING", "b"));
        }
        else
        {
            var text = encoding == "QUOTED-PRINTABLE" ? Decode(line.Value, line.Parameter("CHARSET")) : line.Value;
            translated = ContentLine.Create(line.Name, Structured.Contains(line.Name)
                ? string.Join(';', ContentText.Split(text, ';').Select(part => ContentText.Escape(part.Replace("\\;", ";", StringComparison.Ordinal))))
                : ContentText.Escape(text));
        }

        translated = types.Count == 0 ? translated : translated.WithParameter("TYPE", types);
        return line.Group is { } group ? translated.InGroup(group) : translated;
    }

    private static string Decode(string value, string? charset)
    {
        var source = Encoding.UTF8.GetBytes(value);
        var bytes = new List<byte>(source.Length);
        for (var index = 0; index < source.Length; index++)
        {
            var isCode = source[index] == '=' && index + 2 < source.Length && byte.TryParse(source.AsSpan(index + 1, 2), NumberStyles.AllowHexSpecifier, null, out source[index]);
            bytes.Add(source[index]);
            index += isCode ? 2 : 0;
        }

        // A name of an encoding that nobody knows is treated like none.
        return charset is null || charset.Equals("UTF-8", StringComparison.OrdinalIgnoreCase) ? ContentText.Decode([.. bytes]) : Encoding.Latin1.GetString([.. bytes]);
    }
}
