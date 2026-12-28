using System.Text;
using AngleSharp.Dom;
using Cowlook.Core.Rendering;
using Cowlook.Rendering.Html;
using Cowlook.Rendering.Text;

namespace Cowlook.Rendering;

internal sealed class PlainTextConverter : IPlainTextConverter
{
    private const string QuoteClass = "cowlook-quote";
    private const char FixedSpace = '\u00A0';

    /// <summary>The line above a signature. Mail programs know it by the space at its end.</summary>
    private const string SignatureLine = "-- ";

    public string ToText(string html)
    {
        var source = MarkQuote(html);
        var lines = HtmlToPlainText.Convert(source).Split('\n').Select(line => line.Replace(FixedSpace, ' ')).Select(line => line == SignatureLine ? line : line.TrimEnd()).ToArray();
        if (source.Contains("<blockquote", StringComparison.OrdinalIgnoreCase))
        {
            FillQuotes(lines);
        }

        return string.Join('\n', lines);
    }

    /// <summary>The converter leaves empty lines without a mark, which would tear a quote into pieces.</summary>
    private static void FillQuotes(string[] lines)
    {
        var last = -1;
        for (var index = 0; index < lines.Length; index++)
        {
            if (lines[index].StartsWith('>'))
            {
                if (last >= 0)
                {
                    lines.AsSpan(last + 1, index - last - 1).Fill(">");
                }

                last = index;
            }
            else if (lines[index].Length > 0)
            {
                last = -1;
            }
        }
    }

    /// <summary>With formatting, the quote below an answer is told apart by the line above it. A text needs marks.</summary>
    private static string MarkQuote(string html)
    {
        if (!html.Contains(QuoteClass, StringComparison.Ordinal))
        {
            return html;
        }

        var document = Dom.Parse(html);
        foreach (var quote in document.QuerySelectorAll($"div.{QuoteClass}").ToArray())
        {
            var block = document.CreateElement("blockquote");
            block.Append([.. quote.ChildNodes]);
            quote.Replace(block);
        }

        return Dom.WriteContent(document.Body!);
    }

    public string ToHtml(string text)
    {
        var target = new StringBuilder(text.Length + 256);
        foreach (var line in text.ReplaceLineEndings("\n").Split('\n'))
        {
            target.Append("<div>");
            if (line.Length == 0)
            {
                target.Append("<br>");
            }

            // HTML takes several spaces for one, and one at the beginning or the end for none.
            for (var index = 0; index < line.Length; index++)
            {
                target.Append(line[index] == ' ' && (index == 0 || index == line.Length - 1 || line[index - 1] == ' ') ? "&nbsp;" : HtmlText.Encode(line[index].ToString()));
            }

            target.Append("</div>");
        }

        return target.ToString();
    }
}
