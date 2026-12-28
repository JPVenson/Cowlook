using System.Text.RegularExpressions;
using AngleSharp;
using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using AngleSharp.Html.Parser;
using Xunit;

namespace Cowlook.Rendering.Tests;

/// <summary>
/// Reads output the way a browser would and checks it against rules that were written for the tests. They share no table with
/// the pipeline, so an error in a table is noticed here.
/// </summary>
internal static partial class Frame
{
    private static readonly string[] Dangerous =
    [
        "script", "noscript", "template", "iframe", "frame", "frameset", "object", "embed", "applet", "svg", "math", "link", "title",
        "form", "input", "button", "select", "textarea", "option", "canvas", "audio", "video", "source", "track", "picture", "portal",
        "xmp", "plaintext", "listing", "noembed", "noframes", "dialog", "slot", "marquee", "isindex", "keygen", "foreignobject",
        "annotation-xml", "mglyph", "malignmark", "image", "param", "bgsound", "layer", "ilayer"
    ];

    private static readonly string[] HeadElements = ["meta", "base"];

    private static readonly string[] AddressAttributes =
    [
        "src", "href", "background", "action", "formaction", "data", "poster", "srcset", "srcdoc", "ping", "cite", "longdesc",
        "xlink:href", "manifest", "codebase", "classid", "profile", "lowsrc", "dynsrc", "usemap"
    ];

    public static IHtmlDocument Parse(string html, bool withScripting = false) =>
        new HtmlParser(new HtmlParserOptions { IsScripting = withScripting }, BrowsingContext.New(Configuration.Default)).ParseDocument(html);

    /// <summary>Checks a document for the mail frame and returns it.</summary>
    public static IHtmlDocument AssertHarmless(string html)
    {
        var document = Parse(html);
        AssertHead(document);
        AssertBody(document, html);

        // A browser that runs scripts reads noscript differently. There must be nothing it could read differently.
        Assert.Equal(document.DocumentElement.ToHtml(), Parse(html, withScripting: true).DocumentElement.ToHtml());

        // Writing and reading again must not change anything, or a second consumer would see another document.
        Assert.Equal(document.DocumentElement.ToHtml(), Parse(document.ToHtml()).DocumentElement.ToHtml());
        return document;
    }

    /// <summary>Checks a fragment for the editor or for outgoing mail and returns the element around it.</summary>
    public static IElement AssertHarmlessFragment(string html, bool isOutgoing)
    {
        var document = Parse("<!DOCTYPE html><html><head></head><body>" + html + "</body></html>");
        AssertBody(document, html, isOutgoing);
        Assert.Equal(html, document.Body!.InnerHtml, ignoreAllWhiteSpace: true);
        return document.Body;
    }

    private static void AssertHead(IHtmlDocument document)
    {
        var type = document.Doctype;
        Assert.Equal(("html", "", ""), (type.Name, type.PublicIdentifier ?? "", type.SystemIdentifier ?? ""));
        var head = document.Head!.Children;
        Assert.Equal(["meta", "meta", "base", "style"], head.Take(4).Select(element => element.LocalName));
        Assert.Equal("Content-Security-Policy", head[0].GetAttribute("http-equiv"));
        Assert.Equal($"default-src 'none'; img-src {Services.ImageSource} data:; style-src 'unsafe-inline'; form-action 'none'; base-uri 'none'",
            head[0].GetAttribute("content"));
        Assert.Equal(("referrer", "no-referrer"), (head[1].GetAttribute("name"), head[1].GetAttribute("content")));
        Assert.Equal(("_blank", null), (head[2].GetAttribute("target"), head[2].GetAttribute("href")));
        Assert.Equal("reset", head[3].GetAttribute("data-cl"));
        Assert.Equal(2, document.QuerySelectorAll("meta").Length);
        Assert.Single(document.QuerySelectorAll("base"));
    }

    private static void AssertBody(IHtmlDocument document, string html, bool isOutgoing = false)
    {
        Assert.DoesNotContain(document.Descendants(), node => node is IComment or IProcessingInstruction);
        foreach (var element in document.All)
        {
            Assert.Equal("http://www.w3.org/1999/xhtml", element.NamespaceUri);
            Assert.DoesNotContain(element.LocalName, Dangerous);
            Assert.True(!HeadElements.Contains(element.LocalName) || element.ParentElement == document.Head, element.LocalName);
            Assert.Matches("^[a-z][a-z0-9]*$", element.LocalName);
            foreach (var attribute in element.Attributes)
            {
                AssertAttribute(element, attribute, isOutgoing);
            }

            if (element.LocalName == "style")
            {
                AssertStyle(element.TextContent, isOutgoing, isOwn: element.HasAttribute("data-cl"));
            }
        }

        Assert.DoesNotContain("\0", html, StringComparison.Ordinal);
    }

    private static void AssertAttribute(IElement element, IAttr attribute, bool isOutgoing)
    {
        var name = attribute.Name;
        Assert.Matches("^[a-z][a-z0-9-]*$", name);
        Assert.False(name.StartsWith("on", StringComparison.Ordinal), $"{element.LocalName} {name}");
        if (name == "style")
        {
            AssertStyle(attribute.Value, isOutgoing, isOwn: false);
            return;
        }

        if (!AddressAttributes.Contains(name))
        {
            return;
        }

        var value = attribute.Value;
        if (name == "usemap")
        {
            Assert.StartsWith("#", value, StringComparison.Ordinal);
        }
        else if (name == "href")
        {
            Assert.Contains(element.LocalName, (string[])["a", "area"]);
            Assert.Matches(@"^(https?://([^/?#@]*@)?[a-z0-9\[]|mailto:|tel:|#)", value);
        }
        else
        {
            Assert.True(element.LocalName == "img" || (isOutgoing && name == "background"), $"{element.LocalName} {name}");
            Assert.True(name is "src" or "background", name);
            AssertImage(value, isOutgoing);
        }
    }

    private static void AssertImage(string address, bool isOutgoing)
    {
        if (address.StartsWith("data:", StringComparison.Ordinal))
        {
            Assert.Matches("^data:image/(png|jpeg|gif|webp);base64,[A-Za-z0-9+/=]+$", address);
        }
        else if (isOutgoing)
        {
            Assert.Matches("^(https?://[a-z0-9]|cid:)", address);
        }
        else
        {
            Assert.StartsWith(Services.ImageSource, address, StringComparison.Ordinal);
        }
    }

    private static void AssertStyle(string css, bool isOutgoing, bool isOwn)
    {
        Assert.DoesNotContain("<", css, StringComparison.Ordinal);
        foreach (Match url in CssUrl().Matches(css))
        {
            AssertImage(url.Groups[1].Value, isOutgoing);
        }

        // Inside a string every word is harmless. Outside of it an escape could hide one, so both forms are checked.
        var plain = CssString().Replace(css, "\"\"");
        var decoded = CssEscape().Replace(plain, match => char.ConvertFromUtf32(Convert.ToInt32(match.Groups[1].Value, 16)));
        foreach (var word in (string[])["/*", "expression(", "behavior:", "-moz-binding", "@import", "@font-face", "@keyframes", "@supports",
            "@namespace", "@charset", "image-set", "cross-fade", "position: fixed", "position: sticky", " content:", ": javascript", "attr("])
        {
            Assert.DoesNotContain(word, plain, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(word, decoded, StringComparison.OrdinalIgnoreCase);
        }

        Assert.Equal(CssUrl().Count(css), CssUrlWord().Count(plain));
        if (!isOwn)
        {
            Assert.DoesNotContain("data-cl", decoded, StringComparison.OrdinalIgnoreCase);
            Assert.All(CssVariable().Matches(decoded), match => Assert.Matches("^var\\(--cl-u-[0-9]+, none\\)$", match.Value));
        }
    }

    [GeneratedRegex(@"\\([0-9a-fA-F]{1,6}) ?")]
    private static partial Regex CssEscape();

    [GeneratedRegex("""url\("([^"]*)"\)""")]
    private static partial Regex CssUrl();

    [GeneratedRegex(@"url\s*\(", RegexOptions.IgnoreCase)]
    private static partial Regex CssUrlWord();

    [GeneratedRegex("\"[^\"]*\"")]
    private static partial Regex CssString();

    [GeneratedRegex(@"var\([^)]*\)", RegexOptions.IgnoreCase)]
    private static partial Regex CssVariable();
}
