using System.Text;

namespace Cowlook.Rendering.Text;

/// <summary>
/// Turns text into simple markup: quote levels become blockquotes, addresses become links whose text is the whole address.
/// The number of elements is limited whatever the text looks like. The result still takes the way through the pipeline.
/// </summary>
/// <remarks>
/// The converters of MimeKit create an element for every line. A long log file would exceed the budget for elements.
/// </remarks>
internal static class PlainTextToHtml
{
    /// <summary>After this many elements the rest is written as one block with its quote marks.</summary>
    private const int MaxElements = 20_000;

    /// <summary>Line breaks and runs of spaces stay, and every line has its own direction.</summary>
    private const string BlockStart = "<div style=\"white-space: pre-wrap; unicode-bidi: plaintext\">";

    public static string Convert(string text, bool isFlowed = false, bool deletesSpace = false)
    {
        var target = new StringBuilder(text.Length + 256);
        var (depth, elements, isOpen) = (0, 0, false);
        foreach (var line in TextLines.Read(text, isFlowed, deletesSpace))
        {
            var isFull = elements >= MaxElements;
            if (isOpen && (isFull || line.Depth == depth))
            {
                target.Append('\n');
                if (isFull && line.Depth != depth)
                {
                    target.Append(HtmlText.Encode(new string('>', line.Depth))).Append(' ');
                }
            }
            else
            {
                if (isOpen)
                {
                    target.Append("</div>");
                }

                for (; depth < line.Depth; depth++, elements++)
                {
                    target.Append("<blockquote>");
                }

                for (; depth > line.Depth; depth--)
                {
                    target.Append("</blockquote>");
                }

                target.Append(BlockStart);
                elements++;
                isOpen = true;
            }

            WriteLine(target, line.Text, ref elements);
        }

        target.Append(isOpen ? "</div>" : "");
        for (; depth > 0; depth--)
        {
            target.Append("</blockquote>");
        }

        return target.ToString();
    }

    private static void WriteLine(StringBuilder target, string line, ref int elements)
    {
        var written = 0;
        while (elements < MaxElements && LinkFinder.Find(line, written) is { } link)
        {
            target.Append(HtmlText.Encode(line[written..link.Start]))
                .Append("<a href=\"").Append(HtmlText.EncodeAttribute(line[link])).Append("\">")
                .Append(HtmlText.Encode(line[link])).Append("</a>");
            written = link.End.Value;
            elements++;
        }

        target.Append(HtmlText.Encode(line[written..]));
    }
}
