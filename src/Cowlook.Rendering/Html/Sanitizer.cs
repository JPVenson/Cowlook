using System.Text.RegularExpressions;
using AngleSharp.Css.Dom;
using AngleSharp.Html.Dom;
using Ganss.Xss;

namespace Cowlook.Rendering.Html;

/// <summary>HtmlSanitizer with the allow-lists of cowlook instead of its own, which permit forms, filters and animations.</summary>
internal static partial class Sanitizer
{
    /// <summary>Attributes that editors add and nobody misses.</summary>
    private static readonly string[] Technical =
        ["class", "id", "name", "contenteditable", "spellcheck", "tabindex", "target", "rel", "translate", "draggable"];

    public static void Clean(IHtmlDocument document, Uri? baseUri, RenderCounter counter)
    {
        var sanitizer = new HtmlSanitizer(Options)
        {
            KeepChildNodes = true,
            HtmlParserFactory = Dom.CreateStyleParser,
            DisallowCssPropertyValue = UnsafeValue()
        };
        var rules = 0;
        sanitizer.FilterCssRule += (_, e) =>
            e.Cancel = e.CssRule is ICssStyleRule style && (++rules > RenderPolicy.MaxStyleRules
                || style.SelectorText.Contains("data-cl", StringComparison.OrdinalIgnoreCase)
                || style.SelectorText.Contains("--cl", StringComparison.OrdinalIgnoreCase));
        sanitizer.RemovingTag += (_, _) =>
        {
            counter.RemovedElements++;
            counter.WasReduced = true;
        };
        sanitizer.RemovingAttribute += (_, e) =>
        {
            counter.RemovedAttributes++;
            counter.WasReduced |= !e.Attribute.Name.StartsWith("data-", StringComparison.OrdinalIgnoreCase)
                && !Technical.Contains(e.Attribute.Name, StringComparer.OrdinalIgnoreCase)
                && e.Reason != RemoveReason.StyleAttributeEmpty;
        };
        sanitizer.RemovingStyle += (_, _) => counter.RemovedStyles++;
        sanitizer.RemovingAtRule += (_, _) => counter.RemovedStyles++;
        sanitizer.SanitizeDom(document, null, baseUri?.AbsoluteUri ?? "");
    }

    private static readonly HtmlSanitizerOptions Options = CreateOptions();

    private static HtmlSanitizerOptions CreateOptions()
    {
        var options = HtmlSanitizerOptions.Empty();
        options.AllowedTags.UnionWith(RenderPolicy.Elements);
        options.AllowedAttributes.UnionWith(RenderPolicy.Attributes);
        options.AllowedCssProperties.UnionWith(Css.CssPolicy.Properties);
        options.AllowedSchemes.UnionWith(RenderPolicy.Schemes);
        options.UriAttributes.UnionWith(RenderPolicy.UrlAttributes);
        options.AllowedAtRules.Add(CssRuleType.Style);
        options.AllowedAtRules.Add(CssRuleType.Media);

        // The library would drop the name of anchors and maps against DOM clobbering. Without script there is nothing to clobber.
        options.NamedPropertyTags.Clear();
        return options;
    }

    [GeneratedRegex(@"[<>]|(?:var|env|expression|image-set|image|cross-fade|element|paint|attr|src)\s*\(",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex UnsafeValue();
}
