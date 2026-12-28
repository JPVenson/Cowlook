using System.Text;
using System.Text.RegularExpressions;
using Cowlook.Core.Rendering;
using MimeKit.Text;

namespace Cowlook.Rendering.Text;

/// <summary>Derives text from HTML. It works on the source, so it also serves bodies that the pipeline refuses.</summary>
internal static partial class HtmlToPlainText
{
    public static string Convert(string html, bool withLinks = true)
    {
        var source = html.Length > RenderingLimits.MaxHtmlBytes ? html[..RenderingLimits.MaxHtmlBytes] : html;
        try
        {
            var converter = new HtmlToText { OutputLinkUrls = withLinks, MaxOutputLength = RenderingLimits.MaxHtmlBytes };
            // The library marks headings with "#", which nobody expects in a mail or a preview.
            return converter.Convert(Heading().Replace(source, "<$1p")).ReplaceLineEndings("\n").Trim('\n', ' ');
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // Nested too deep, the text would grow beyond its limit, or the library did not expect the input.
            return ReadText(source);
        }
    }

    /// <summary>Collects the bare text. It needs no memory of what is open, so nothing can be nested too deep.</summary>
    private static string ReadText(string html)
    {
        using var reader = new StringReader(html);
        var tokenizer = new HtmlTokenizer(reader) { DecodeCharacterReferences = true };
        var text = new StringBuilder();
        var isSkipped = false;
        while (tokenizer.ReadNextToken(out var token))
        {
            if (token is HtmlTagToken tag)
            {
                if (tag.Id is HtmlTagId.Style or HtmlTagId.Script or HtmlTagId.Title)
                {
                    isSkipped = !tag.IsEndTag;
                }

                if (tag.Id is HtmlTagId.P or HtmlTagId.Div or HtmlTagId.Br or HtmlTagId.TR or HtmlTagId.LI or HtmlTagId.BlockQuote
                    && text.Length > 0 && text[^1] != '\n')
                {
                    text.Append('\n');
                }
            }
            else if (!isSkipped && token.Kind == HtmlTokenKind.Data)
            {
                AppendCollapsed(text, ((HtmlDataToken)token).Data);
            }
        }

        return text.ToString().Trim();
    }

    private static void AppendCollapsed(StringBuilder target, string data)
    {
        foreach (var c in data)
        {
            if (!char.IsWhiteSpace(c))
            {
                target.Append(c);
            }
            else if (target.Length > 0 && !char.IsWhiteSpace(target[^1]))
            {
                target.Append(' ');
            }
        }
    }

    [GeneratedRegex(@"<(/?)h[1-6](?=[\s>/])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Heading();
}
