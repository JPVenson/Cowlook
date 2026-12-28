using System.Text;

namespace Cowlook.Rendering.Text;

/// <summary>Reads plain text line by line, takes the quote marks off and joins flowed lines (RFC 3676).</summary>
internal static class TextLines
{
    /// <summary>Marks beyond this depth stay in the text.</summary>
    public const int MaxQuoteDepth = 20;

    private const string SignatureMark = "-- ";

    public static IEnumerable<TextLine> Read(string text, bool isFlowed, bool deletesSpace)
    {
        if (!isFlowed)
        {
            foreach (var line in Split(text))
            {
                yield return ReadFixed(line);
            }

            yield break;
        }

        var paragraph = new StringBuilder();
        int? depth = null;
        foreach (var line in Split(text))
        {
            var (lineDepth, content) = ReadFlowed(line);
            if (depth is not null && (depth != lineDepth || content == SignatureMark))
            {
                yield return new(depth.Value, paragraph.ToString());
                paragraph.Clear();
                depth = null;
            }

            var continues = content.EndsWith(' ') && content != SignatureMark;
            paragraph.Append(continues && deletesSpace ? content.AsSpan(0, content.Length - 1) : content);
            depth = lineDepth;
            if (!continues)
            {
                yield return new(lineDepth, paragraph.ToString());
                paragraph.Clear();
                depth = null;
            }
        }

        if (depth is not null)
        {
            yield return new(depth.Value, paragraph.ToString());
        }
    }

    /// <summary>The text of a message as people read it: flowed lines joined, quote marks kept.</summary>
    public static string Unfold(string text, bool isFlowed, bool deletesSpace)
    {
        if (!isFlowed)
        {
            return string.Join('\n', Split(text));
        }

        var result = new StringBuilder(text.Length);
        foreach (var line in Read(text, isFlowed: true, deletesSpace))
        {
            result.Append('>', line.Depth).Append(line.Depth > 0 ? " " : "").Append(line.Text).Append('\n');
        }

        return result.ToString(0, Math.Max(0, result.Length - 1));
    }

    private static IEnumerable<string> Split(string text)
    {
        var start = 0;
        while (start < text.Length)
        {
            var end = text.AsSpan(start).IndexOfAny('\r', '\n');
            if (end < 0)
            {
                yield return text[start..];
                yield break;
            }

            yield return text.Substring(start, end);
            start += end + (text[start + end] == '\r' && start + end + 1 < text.Length && text[start + end + 1] == '\n' ? 2 : 1);
        }
    }

    /// <summary>In fixed text people and programs write "&gt;&gt;" as well as "&gt; &gt;".</summary>
    private static TextLine ReadFixed(string line)
    {
        var (at, depth) = (0, 0);
        while (at < line.Length && depth < MaxQuoteDepth)
        {
            var mark = depth > 0 && line[at] == ' ' ? at + 1 : at;
            if (mark >= line.Length || line[mark] != '>')
            {
                break;
            }

            at = mark + 1;
            depth++;
        }

        return new(depth, depth > 0 && at < line.Length && line[at] == ' ' ? line[(at + 1)..] : line[at..]);
    }

    private static TextLine ReadFlowed(string line)
    {
        var depth = line.AsSpan().IndexOfAnyExcept('>');
        depth = Math.Min(depth < 0 ? line.Length : depth, MaxQuoteDepth);
        return new(depth, depth < line.Length && line[depth] == ' ' ? line[(depth + 1)..] : line[depth..]);
    }
}
