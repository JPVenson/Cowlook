using System.Buffers;

namespace Cowlook.Rendering.Text;

/// <summary>Finds complete addresses in text: http, https and mailto. A bare host or mail address stays text (10-security, 3.9).</summary>
internal static class LinkFinder
{
    private static readonly SearchValues<string> Schemes =
        SearchValues.Create(["http://", "https://", "mailto:"], StringComparison.OrdinalIgnoreCase);

    public static Range? Find(string text, int from)
    {
        while (from < text.Length)
        {
            var found = text.AsSpan(from).IndexOfAny(Schemes);
            if (found < 0)
            {
                return null;
            }

            var start = from + found;
            var end = EndOf(text, start);
            var content = text.IndexOf(':', start) + 1;
            content += text.AsSpan(content).StartsWith("//", StringComparison.Ordinal) ? 2 : 0;
            if ((start == 0 || !char.IsLetterOrDigit(text[start - 1])) && end > content)
            {
                return start..end;
            }

            from = Math.Max(end, content);
        }

        return null;
    }

    private static int EndOf(string text, int start)
    {
        var end = start;
        var (round, square) = (0, 0);
        for (; end < text.Length && !char.IsWhiteSpace(text[end]) && !char.IsControl(text[end]) && text[end] is not ('<' or '>' or '"'); end++)
        {
            round += text[end] switch { '(' => 1, ')' => -1, _ => 0 };
            square += text[end] switch { '[' => 1, ']' => -1, _ => 0 };
        }

        // Punctuation at the end belongs to the sentence, and so does a parenthesis that was opened before the address.
        for (; end > start; end--)
        {
            var last = text[end - 1];
            if (last == ')' && round < 0)
            {
                round++;
            }
            else if (last == ']' && square < 0)
            {
                square++;
            }
            else if (last is not ('.' or ',' or ';' or ':' or '!' or '?' or '\'' or '*' or '_' or '\u2026' or '\u201D' or '\u2019'))
            {
                break;
            }
        }

        return end;
    }
}
