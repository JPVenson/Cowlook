using System.Net;
using System.Text.RegularExpressions;

namespace Cowlook.Client.Core.Services;

/// <summary>Turns a text of the settings into markup for the editor and back, for somebody who changes their mind. What is stored comes from the server.</summary>
public static partial class ReplyMarkup
{
    private const string Blocks = "(?:div|p|ul|ol|li|table|tr|blockquote|pre|h[1-6])";

    public static string ToHtml(string? text) => string.IsNullOrEmpty(text) ? "" : string.Concat(text.ReplaceLineEndings("\n").Split('\n')
        .Select(line => $"<div>{(line.Length == 0 ? "<br>" : WebUtility.HtmlEncode(line).Replace("  ", "&nbsp; ", StringComparison.Ordinal))}</div>"));

    public static string ToText(string? html)
    {
        var text = Spaces().Replace(html ?? "", " ");
        text = LastBreak().Replace(text, "");
        text = BlockAfterText().Replace(text, "\n$0");
        text = BlockEnds().Replace(text, "\n");
        text = Break().Replace(text, "\n");
        text = Item().Replace(text, "- ");
        return WebUtility.HtmlDecode(Tag().Replace(text, "")).Replace('\u00A0', ' ').TrimEnd();
    }

    [GeneratedRegex(@"[ \t\r\n]+")]
    private static partial Regex Spaces();

    /// <summary>Editors put one into an empty line to keep it open.</summary>
    [GeneratedRegex($"<br[^>]*>(?=</{Blocks}>)", RegexOptions.IgnoreCase)]
    private static partial Regex LastBreak();

    /// <summary>The first line of an editor often has no block of its own.</summary>
    [GeneratedRegex($@"(?<!^|</?{Blocks}\b[^>]*>)<{Blocks}\b[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex BlockAfterText();

    [GeneratedRegex($"(?:</{Blocks}> ?)+", RegexOptions.IgnoreCase)]
    private static partial Regex BlockEnds();

    [GeneratedRegex("<br[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex Break();

    [GeneratedRegex(@"<li\b[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex Item();

    [GeneratedRegex("<[^>]*>")]
    private static partial Regex Tag();
}
