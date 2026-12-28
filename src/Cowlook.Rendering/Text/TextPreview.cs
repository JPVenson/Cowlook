using System.Globalization;
using System.Text;
using Cowlook.Core.Rendering;

namespace Cowlook.Rendering.Text;

/// <summary>The first words of a message on one line.</summary>
internal static class TextPreview
{
    /// <summary>How much of a body is looked at. Newsletters begin with a long style sheet.</summary>
    public const int MaxBytes = 256 * 1024;

    public static string FromHtml(string html) => Shorten(HtmlToPlainText.Convert(html, withLinks: false));

    /// <summary>The quoted lines come last, because the reader knows them already.</summary>
    public static string FromText(string text, bool isFlowed, bool deletesSpace)
    {
        var lines = TextLines.Read(text, isFlowed, deletesSpace).ToArray();
        var own = Shorten(string.Join('\n', lines.Where(line => line.Depth == 0).Select(line => line.Text)));
        return own.Length > 0 ? own : Shorten(string.Join('\n', lines.Select(line => line.Text)));
    }

    /// <summary>
    /// Collapses white space, drops characters without a visible form and cuts between characters. Newsletters fill the
    /// preview with invisible characters, and bidirectional controls would reorder the list around it.
    /// </summary>
    private static string Shorten(string text)
    {
        var target = new StringBuilder(RenderingLimits.MaxPreviewLength);
        var isSpaceDue = false;
        foreach (var rune in text.EnumerateRunes())
        {
            if (Rune.IsWhiteSpace(rune) || rune.Value is 0x2800 or 0x3164)
            {
                isSpaceDue = target.Length > 0;
                continue;
            }

            // Inside a word the two joiners mean something: they shape Persian letters and combine emoji.
            var isJoiner = rune.Value is 0x200C or 0x200D && !isSpaceDue && target.Length > 0;
            if (Rune.IsControl(rune) || rune.Value is 0x34F or 0xAD
                || (Rune.GetUnicodeCategory(rune) == UnicodeCategory.Format && !isJoiner))
            {
                continue;
            }

            if (target.Length + (isSpaceDue ? 1 : 0) + rune.Utf16SequenceLength > RenderingLimits.MaxPreviewLength)
            {
                break;
            }

            target.Append(isSpaceDue ? " " : "").Append(rune);
            isSpaceDue = false;
        }

        return target.ToString();
    }
}
