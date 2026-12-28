using System.Collections.Frozen;

namespace Cowlook.Rendering.Html;

/// <summary>
/// The allow-lists and budgets of the pipeline (10-security, 3.4 and 3.5). They were written from the HTML specification and
/// narrowed from the MIT-licensed defaults of HtmlSanitizer. A change needs a new
/// <see cref="Cowlook.Core.Rendering.RenderingLimits.PipelineVersion"/>.
/// </summary>
internal static class RenderPolicy
{
    public const int MaxElements = 50_000;

    /// <summary>Elements, text and comments. Without it two million empty comments would pass as one element.</summary>
    public const int MaxNodes = 200_000;

    public const int MaxDepth = 256;
    public const int MaxAttributeChars = 4 * 1024 * 1024;
    public const int MaxAttributeLength = 64 * 1024;

    /// <summary>Removing attributes takes quadratic time in their number.</summary>
    public const int MaxAttributesPerElement = 256;

    public const int MaxStyleElements = 32;
    public const int MaxStyleLength = 128 * 1024;
    public const int MaxTotalStyleLength = 512 * 1024;
    public const int MaxStyleRules = 5_000;
    public const int MaxMediaDepth = 3;
    public const int MaxRemoteReferences = 200;
    public const int MaxLinks = 5_000;
    public const int MaxOutputLength = 4 * 1024 * 1024;

    /// <summary>Text within its limit always fits, even if it consists of ampersands. There is nothing left to fall back to.</summary>
    public const int MaxTextOutputLength = 8 * 1024 * 1024;
    public const int MaxUrlLength = 8_192;
    public const int MaxNameLength = 128;

    /// <summary>A tree that is not the same after this many rounds of writing and reading is refused.</summary>
    public const int MaxRounds = 4;

    public static readonly TimeSpan MaxTime = TimeSpan.FromSeconds(2);

    public static readonly FrozenSet<string> Elements = Names(
        "html head body style "
        + "div span p br hr pre blockquote center h1 h2 h3 h4 h5 h6 "
        + "a img map area "
        + "table thead tbody tfoot tr td th caption col colgroup "
        + "ul ol li dl dt dd "
        + "b i u s em strong small big sub sup strike tt font code kbd samp var cite q abbr acronym "
        + "address dfn del ins mark time bdi bdo wbr "
        + "figure figcaption section article header footer nav aside main details summary label");

    /// <summary>Deleted together with their content. Every element outside the HTML namespace is deleted as well.</summary>
    public static readonly FrozenSet<string> DeletedWithContent = Names(
        "script noscript template iframe frame frameset object embed applet svg math "
        + "title link meta base "
        + "input select option optgroup textarea datalist output keygen meter progress "
        + "canvas audio video source track xmp plaintext listing noembed noframes dialog slot");

    private static readonly FrozenSet<string> GlobalAttributes = Names(
        "id class style title lang dir role hidden aria-label aria-labelledby aria-describedby aria-hidden aria-level "
        + "width height align valign bgcolor color border cellpadding cellspacing colspan rowspan nowrap face size hspace vspace "
        + "span scope headers abbr summary start reversed value type clear noshade open datetime");

    private static readonly FrozenDictionary<string, FrozenSet<string>> ElementAttributes =
        new Dictionary<string, FrozenSet<string>>(StringComparer.Ordinal)
        {
            ["a"] = Names("href shape coords name"),
            ["area"] = Names("href shape coords alt"),
            ["img"] = Names("src alt usemap ismap"),
            ["map"] = Names("name"),
            ["body"] = Names("background text link vlink alink"),
            ["table"] = Names("background"),
            ["td"] = Names("background"),
            ["th"] = Names("background")
        }.ToFrozenDictionary(StringComparer.Ordinal);

    public static readonly FrozenSet<string> Attributes =
        GlobalAttributes.Concat(ElementAttributes.Values.SelectMany(names => names)).ToFrozenSet(StringComparer.Ordinal);

    public static readonly FrozenSet<string> Roles = Names("presentation none img heading list listitem separator");

    public static readonly string[] Schemes = ["http", "https", "mailto", "tel", "cid", "data"];

    public static readonly string[] UrlAttributes = ["href", "src", "background"];

    public static bool IsAttributeAllowed(string element, string attribute) =>
        GlobalAttributes.Contains(attribute)
        || (ElementAttributes.TryGetValue(element, out var own) && own.Contains(attribute));

    private static FrozenSet<string> Names(string names) => names.Split(' ').ToFrozenSet(StringComparer.Ordinal);
}
