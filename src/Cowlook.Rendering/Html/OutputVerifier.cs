using System.Globalization;
using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using Cowlook.Rendering.Css;

namespace Cowlook.Rendering.Html;

/// <summary>
/// Checks a finished document against the allow-lists without any help from the sanitiser (10-security, 3.3, P8). It knows
/// what cowlook adds and accepts nothing else. A failure means a defect of the pipeline, so the result is not shown.
/// </summary>
internal sealed class OutputVerifier(PipelineRequest request, PostPass post, string generatedStyle)
{
    private readonly int _references = post.References.ToContent().References.Count;
    private readonly HashSet<string> _images = [.. post.References.Addresses.Values, .. post.Images.ContentIds
        .Select(post.Images.Resolve).OfType<string>()];
    private readonly HashSet<IElement> _ownElements = [];

    public bool IsSafe(IHtmlDocument document)
    {
        if (request.Profile == RenderProfile.Read && !IsOwnHead(document))
        {
            return false;
        }

        return Dom.Walk(document).All(item => item.Node switch
        {
            IElement element => _ownElements.Contains(element) || IsSafeElement(element),
            IText or IDocumentType => true,
            _ => false
        });
    }

    /// <summary>The head starts with exactly the elements that cowlook writes.</summary>
    private bool IsOwnHead(IHtmlDocument document)
    {
        var expected = FrameHead.Create(document, request.ImageSource, generatedStyle);
        var actual = document.Head!.Children.Take(expected.Count).ToArray();
        _ownElements.UnionWith(actual);
        return actual.Length == expected.Count
            && actual.Zip(expected).All(pair => pair.First.LocalName == pair.Second.LocalName
                && pair.First.TextContent == pair.Second.TextContent && Dom.IsSame(Wrap(pair.First), Wrap(pair.Second)));

        INode Wrap(IElement element)
        {
            var parent = document.CreateElement("div");
            parent.AppendChild(element.Clone(deep: true));
            return parent;
        }
    }

    private bool IsSafeElement(IElement element) =>
        element.NamespaceUri == NamespaceNames.HtmlUri
        && RenderPolicy.Elements.Contains(element.LocalName)
        && element.Attributes.All(attribute => IsSafeAttribute(element, attribute))
        && (element.LocalName != "style" || (request.KeepsStyleElements && element.Attributes.Length == 0 && IsSafeSheet(element.TextContent)));

    private bool IsSafeAttribute(IElement element, IAttr attribute)
    {
        var (name, value) = (attribute.Name, attribute.Value);
        if (attribute.NamespaceUri is not null)
        {
            return false;
        }

        return (element.LocalName, name) switch
        {
            ("html", "lang" or "dir") => true,
            ("html", "data-cl-images") => value == "on" && post.References.Addresses.Count > 0,
            ("html", _) => false,
            ("a" or "area", "href") => IsSafeLink(value),
            ("a" or "area", "target") => !request.IsOutgoing && value is "_blank" or "_self",
            ("a" or "area", "rel") => !request.IsOutgoing && value == "noopener noreferrer",
            ("a" or "area", "data-cl-w") => IsNumber(value, post.Warnings.Count),
            ("img", "src") => IsSafeImage(value),
            ("img", "data-cl-r") => IsNumber(value, _references),
            (_, "data-cl-b") => IsNumber(value, _references),
            (_, "background") => request.IsOutgoing && RenderPolicy.IsAttributeAllowed(element.LocalName, name) && IsSafeImage(value),
            (_, "style") => IsSafeInline(value),
            _ => RenderPolicy.IsAttributeAllowed(element.LocalName, name)
        };
    }

    private static bool IsNumber(string value, int maximum) =>
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number >= 1 && number <= maximum;

    /// <summary>The address has to be exactly what the policy would write for it.</summary>
    private static bool IsSafeLink(string value) => UrlPolicy.ReadLink(value, null, out _) == value;

    private bool IsSafeImage(string value) =>
        _images.Contains(value)
        || UrlPolicy.ReadDataImage(value) == value
        || (request.IsOutgoing && UrlPolicy.ReadRemote(value, null) is { } target && UrlPolicy.Write(target) == value);

    private bool IsSafeInline(string value)
    {
        var declarations = CssParser.ReadDeclarations(value, out var dropped);
        return dropped == 0 && declarations.All(IsSafeDeclaration) && CssWriter.Write(declarations) == value;
    }

    private bool IsSafeSheet(string value)
    {
        var rules = CssParser.ReadRules(value, out var dropped);
        return dropped == 0 && !value.Contains('<', StringComparison.Ordinal) && rules.All(IsSafeRule) && CssWriter.Write(rules) == value;
    }

    private bool IsSafeRule(CssRule rule) => rule switch
    {
        CssMediaRule media => CssPolicy.IsSafeMediaQuery(media.Query) && media.Rules.All(IsSafeRule),
        CssStyleRule style => CssPolicy.IsSafeSelector(style.Selector) && style.Declarations.All(IsSafeDeclaration),
        _ => false
    };

    private bool IsSafeDeclaration(CssDeclaration declaration)
    {
        var plain = CssPolicy.IsUrlProperty(declaration.Name) && request.Profile == RenderProfile.Read
            ? CssReference.Without(declaration, _references)
            : declaration;
        return CssPolicy.Properties.Contains(plain.Name) && CssPolicy.IsSafeValue(plain)
            && !(request.EntersEditor && CssPolicy.IsPositioning(plain.Name))
            && plain.Value.All(token => token.Kind != CssTokenKind.Url || IsSafeImage(token.Text));
    }
}
