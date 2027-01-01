using AngleSharp.Dom;
using Cowlook.Core.Rendering;
using Cowlook.Rendering.Css;

namespace Cowlook.Rendering.Html;

/// <summary>
/// Reads every style again after the sanitiser, checks each token against <see cref="CssPolicy"/>, replaces addresses and
/// collects colours. Nothing of the original text is copied: what is written comes from the tokens that were checked.
/// </summary>
internal sealed class StylePass(
    PipelineRequest request, RemoteReferences references, InlineImages images, OutgoingAddresses outgoing, RenderCounter counter)
{
    private static readonly CssToken None = new(CssTokenKind.Ident, "none");

    private readonly Dictionary<IElement, List<CssDeclaration>> _inline = [];
    private readonly List<(IElement Element, List<CssRule> Rules)> _sheets = [];
    private readonly Dictionary<CssDeclaration, ColourFact> _facts = new(ReferenceEqualityComparer.Instance);

    public bool HasOwnColours { get; private set; }

    public void Note(ColourFact fact) => HasOwnColours |= fact == ColourFact.Own;

    /// <summary>The checked declarations of an element that was read before.</summary>
    public IReadOnlyList<CssDeclaration> InlineOf(IElement element) => _inline.GetValueOrDefault(element) ?? [];

    public void ReadInline(IElement element, Uri? baseUri)
    {
        if (element.GetAttribute("style") is not { } text)
        {
            return;
        }

        var declarations = CssParser.ReadDeclarations(text, out var dropped);
        counter.RemovedStyles += dropped;
        _inline.Add(element, Check(declarations, baseUri, isConditional: false, isLinkRule: false));
    }

    public void ReadSheet(IElement element, Uri? baseUri)
    {
        var rules = CssParser.ReadRules(element.TextContent, out var dropped);
        counter.RemovedStyles += dropped;
        _sheets.Add((element, Check(rules, baseUri, isConditional: false)));
    }

    /// <summary>Writes all styles once it is known whether the message has colours of its own.</summary>
    public void Write()
    {
        foreach (var (element, declarations) in _inline)
        {
            var text = CssWriter.Write(Settle(declarations));
            if (text.Length == 0)
            {
                element.RemoveAttribute("style");
            }
            else
            {
                element.SetAttribute("style", text);
            }
        }

        var empty = new List<INode>();
        foreach (var (element, rules) in _sheets)
        {
            var text = CssWriter.Write(Settle(rules));
            element.TextContent = text;
            if (text.Length == 0)
            {
                empty.Add(element);
            }
        }

        Dom.Remove(empty);
    }

    // The nesting is limited by the parser.
    private List<CssRule> Check(List<CssRule> rules, Uri? baseUri, bool isConditional)
    {
        var result = new List<CssRule>();
        foreach (var rule in rules)
        {
            if (rule is CssMediaRule media && CssPolicy.IsSafeMediaQuery(media.Query))
            {
                result.Add(media with { Rules = Check([.. media.Rules], baseUri, isConditional: true) });
            }
            else if (rule is CssStyleRule style && CssPolicy.IsSafeSelector(style.Selector)
                && ++counter.StyleRules <= RenderPolicy.MaxStyleRules)
            {
                result.Add(style with
                {
                    Declarations = Check([.. style.Declarations], baseUri, isConditional || CssPolicy.IsDynamic(style.Selector),
                        CssPolicy.AddressesLinksOnly(style.Selector))
                });
            }
            else
            {
                counter.RemovedStyles++;
            }
        }

        return result;
    }

    private List<CssDeclaration> Check(
        List<CssDeclaration> declarations, Uri? baseUri, bool isConditional, bool isLinkRule)
    {
        var result = new List<CssDeclaration>();
        foreach (var declaration in CssShorthand.Collapse(declarations))
        {
            if (!CssPolicy.Properties.Contains(declaration.Name) || !CssPolicy.IsSafeValue(declaration)
                || (request.EntersEditor && CssPolicy.IsPositioning(declaration.Name)))
            {
                counter.RemovedStyles++;
                counter.Note(declaration.Name);
                continue;
            }

            var fact = ColourRule.Classify(declaration, isLinkRule);
            Note(fact);
            var kept = declaration.Value.Any(token => token.Kind == CssTokenKind.Url)
                ? declaration with { Value = [.. declaration.Value.SelectMany(token => ReplaceAddress(token, baseUri, isConditional))] }
                : declaration;
            _facts.Add(kept, fact);
            result.Add(kept);
        }

        return result;
    }

    private IReadOnlyList<CssToken> ReplaceAddress(CssToken token, Uri? baseUri, bool isConditional)
    {
        if (token.Kind != CssTokenKind.Url)
        {
            return [token];
        }

        if (request.IsOutgoing && !outgoing.AllowsPictures)
        {
            return [None];
        }

        var address = token.Text;
        if (UrlPolicy.ReadContentId(address) is { } contentId)
        {
            return [ToUrl(images.Resolve(contentId))];
        }

        if (UrlPolicy.IsData(address))
        {
            return [ToUrl(images.ResolveData(address))];
        }

        if (request.IsOutgoing && outgoing.ContentIdOf(address) is { } ownId)
        {
            return [ToUrl(images.Resolve(ownId))];
        }

        if (UrlPolicy.ReadRemote(address, baseUri) is not { } target)
        {
            return [None];
        }

        return request.Profile switch
        {
            RenderProfile.Read when !isConditional
                && references.Register(RemoteReferenceKind.Background, target) is { } index => CssReference.Write(index),
            RenderProfile.OutgoingBody or RenderProfile.OutgoingQuote when !outgoing.IsOwn(target) =>
                [ToUrl(CssPreparation.EncodeAddress(UrlPolicy.Write(target)))],
            _ => [None]
        };
    }

    private static CssToken ToUrl(string? address) => address is null ? None : new(CssTokenKind.Url, address);

    private IEnumerable<CssRule> Settle(IEnumerable<CssRule> rules)
    {
        foreach (var rule in rules)
        {
            CssRule settled = rule switch
            {
                CssMediaRule media => media with { Rules = [.. Settle(media.Rules)] },
                CssStyleRule style => style with { Declarations = [.. Settle(style.Declarations)] },
                _ => throw new InvalidOperationException("Unknown rule.")
            };
            if (settled is CssMediaRule { Rules.Count: > 0 } or CssStyleRule { Declarations.Count: > 0 })
            {
                yield return settled;
            }
        }
    }

    /// <summary>
    /// Takes the defaults out of a message without colours of its own, so that it follows the theme. Black text becomes the
    /// text colour of the canvas instead of vanishing, because inside a link it would otherwise turn into the link colour.
    /// </summary>
    private IEnumerable<CssDeclaration> Settle(IEnumerable<CssDeclaration> declarations)
    {
        if (HasOwnColours || request.Profile != RenderProfile.Read)
        {
            return declarations;
        }

        return declarations.Select(declaration => _facts[declaration] switch
        {
            ColourFact.DefaultText => declaration with { Value = [new(CssTokenKind.Ident, "canvastext")] },
            ColourFact.DefaultBackground or ColourFact.Link => null,
            ColourFact.DefaultLine => ColourRule.WithoutColours(declaration.Value) is { Count: > 0 } rest
                ? declaration with { Value = rest }
                : null,
            _ => declaration
        }).OfType<CssDeclaration>();
    }
}
