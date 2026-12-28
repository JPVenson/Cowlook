using System.Collections.Frozen;

namespace Cowlook.Rendering.Css;

/// <summary>
/// What a style may contain (10-security, 3.4). The tables were written from the CSS specifications. A change needs a new
/// <see cref="Cowlook.Core.Rendering.RenderingLimits.PipelineVersion"/>.
/// </summary>
internal static class CssPolicy
{
    /// <summary>Marks everything cowlook adds. A style of the sender must not be able to address it.</summary>
    private static readonly string[] OwnNames = ["data-cl", "--cl"];

    // color-scheme is missing on purpose: the parent page decides between light and dark (D-113). With it a sender could
    // turn the light card dark.
    public static readonly FrozenSet<string> Properties = Expand(
        "color opacity",
        "background background-color background-image background-position background-position-x background-position-y",
        "background-repeat background-repeat-x background-repeat-y background-size background-clip background-origin",
        "border border-width border-style border-color border-spacing border-collapse",
        "border-{top,right,bottom,left} border-{top,right,bottom,left}-{width,style,color}",
        "border-{block,inline} border-{block,inline}-{width,style,color}",
        "border-{block,inline}-{start,end} border-{block,inline}-{start,end}-{width,style,color}",
        "border-radius border-{top,bottom}-{left,right}-radius border-{start,end}-{start,end}-radius",
        "outline outline-width outline-style outline-color outline-offset box-shadow",
        "margin margin-{top,right,bottom,left} margin-{block,inline} margin-{block,inline}-{start,end}",
        "padding padding-{top,right,bottom,left} padding-{block,inline} padding-{block,inline}-{start,end}",
        "width height min-{width,height} max-{width,height} {inline,block}-size {min,max}-{inline,block}-size",
        "box-sizing display visibility float clear overflow overflow-x overflow-y vertical-align",
        "position top right bottom left z-index",
        "flex flex-{basis,direction,flow,grow,shrink,wrap} order align-{content,items,self} justify-content",
        "gap row-gap column-gap grid grid-area grid-auto-{columns,flow,rows} grid-column grid-column-{start,end,gap}",
        "grid-gap grid-row grid-row-{start,end,gap} grid-template grid-template-{areas,columns,rows}",
        "caption-side empty-cells table-layout",
        "font font-{family,size,style,variant,weight,stretch} line-height letter-spacing word-spacing",
        "text-align text-align-last text-decoration text-decoration-{color,line,style,thickness} text-indent",
        "text-transform text-overflow text-shadow white-space word-break word-wrap overflow-wrap hyphens",
        "direction unicode-bidi writing-mode tab-size quotes list-style list-style-{position,type}",
        "columns column-{count,fill,rule,rule-color,rule-style,rule-width,span,width}",
        "object-fit object-position image-rendering",
        "break-{after,before,inside} page-break-{after,before,inside} orphans widows");

    private static readonly FrozenSet<string> Functions = Names(
        "rgb rgba hsl hsla hwb lab lch oklab oklch color color-mix calc min max clamp minmax repeat fit-content "
        + "linear-gradient radial-gradient conic-gradient "
        + "repeating-linear-gradient repeating-radial-gradient repeating-conic-gradient");

    private static readonly FrozenSet<string> SelectorFunctions = Names(
        "not is where has nth-child nth-last-child nth-of-type nth-last-of-type lang dir");

    /// <summary>State that changes while the message is read. A picture that depends on it would report the reader.</summary>
    private static readonly FrozenSet<string> DynamicPseudoClasses = Names(
        "hover active focus focus-within focus-visible target target-within checked visited open");

    /// <summary>Takes an element out of its place, possibly over something else.</summary>
    public static bool IsPositioning(string property) =>
        property is "position" or "top" or "right" or "bottom" or "left" or "z-index";

    public static bool IsUrlProperty(string property) => property is "background" or "background-image";

    /// <summary>
    /// Whether every token of a value is harmless. Addresses count as harmless here; the caller replaces them. var(), which only
    /// cowlook writes, does not pass.
    /// </summary>
    public static bool IsSafeValue(CssDeclaration declaration)
    {
        if (declaration.Name == "position"
            && declaration.Value.Any(token => token.IsIdent("fixed") || token.IsIdent("sticky")))
        {
            return false;
        }

        return declaration.Value.All(token => token.Kind switch
        {
            CssTokenKind.Function => Functions.Contains(token.Text),
            CssTokenKind.Url => IsUrlProperty(declaration.Name),
            CssTokenKind.Dimension => token.Unit.All(char.IsAsciiLetter),
            CssTokenKind.Delim => token.Text is "+" or "-" or "*" or "/",
            CssTokenKind.Hash => token.Text.All(char.IsAsciiHexDigit),
            CssTokenKind.Ident => !token.Text.StartsWith("--", StringComparison.Ordinal) && !IsScriptWord(token.Text),
            CssTokenKind.Whitespace or CssTokenKind.String or CssTokenKind.Number or CssTokenKind.Percentage
                or CssTokenKind.Comma or CssTokenKind.OpenParen or CssTokenKind.CloseParen => true,
            CssTokenKind.OpenSquare or CssTokenKind.CloseSquare => declaration.Name.StartsWith("grid", StringComparison.Ordinal),
            _ => false
        });
    }

    public static bool IsSafeSelector(IReadOnlyList<CssToken> selector) =>
        selector.Count > 0 && IsBalanced(selector) && selector.All(token => token.Kind switch
        {
            CssTokenKind.Function => SelectorFunctions.Contains(token.Text),
            CssTokenKind.Dimension => IsStep(token.Unit),
            CssTokenKind.Delim => token.Text is "." or "*" or ">" or "+" or "~" or "-" or "=" or "|" or "^" or "$",
            CssTokenKind.Ident or CssTokenKind.Hash or CssTokenKind.String =>
                !OwnNames.Any(name => token.Text.Contains(name, StringComparison.OrdinalIgnoreCase)),
            CssTokenKind.Whitespace or CssTokenKind.Colon or CssTokenKind.Comma or CssTokenKind.Number
                or CssTokenKind.CloseParen or CssTokenKind.OpenSquare or CssTokenKind.CloseSquare => true,
            _ => false
        });

    /// <summary>The n of :nth-child(2n+1), which reads as a unit. "2n-1" is a single token.</summary>
    private static bool IsStep(string unit) =>
        unit is "n" or "N" or "n-" or "N-" || (unit.Length > 2 && unit[0] is 'n' or 'N' && unit[1] == '-' && unit.AsSpan(2).IndexOfAnyExceptInRange('0', '9') < 0);

    /// <summary>
    /// Queries about the colour scheme do not pass. In R1.0 the parent page alone decides about dark display (D-113), and a
    /// browser may answer the query from the operating system instead of the frame.
    /// </summary>
    public static bool IsSafeMediaQuery(IReadOnlyList<CssToken> query) =>
        IsBalanced(query) && query.All(token => token.Kind switch
        {
            CssTokenKind.Ident => !token.IsIdent("prefers-color-scheme")
                && !token.Text.StartsWith("--", StringComparison.Ordinal),
            CssTokenKind.Dimension => token.Unit.All(char.IsAsciiLetter),
            CssTokenKind.Delim => token.Text is ">" or "=" or "/",
            CssTokenKind.Whitespace or CssTokenKind.Colon or CssTokenKind.Comma or CssTokenKind.Number
                or CssTokenKind.OpenParen or CssTokenKind.CloseParen => true,
            _ => false
        });

    public static bool IsDynamic(IReadOnlyList<CssToken> selector) =>
        selector.Any(token => token.Kind == CssTokenKind.Ident && DynamicPseudoClasses.Contains(token.Text));

    /// <summary>
    /// Whether every selector of the list ends in a link: the element a, :link, :visited or the class of Office programs.
    /// Colours of such a rule are defaults (10-security, 5.1).
    /// </summary>
    public static bool AddressesLinksOnly(IReadOnlyList<CssToken> selector)
    {
        var isLink = false;
        var depth = 0;
        CssToken? before = null;
        foreach (var token in selector)
        {
            if (depth == 0)
            {
                if (token.Kind == CssTokenKind.Comma)
                {
                    if (!isLink)
                    {
                        return false;
                    }

                    isLink = false;
                }
                else if (IsCombinator(token))
                {
                    isLink = false;
                }
                else
                {
                    isLink |= IsLink(before, token);
                }
            }

            depth += token.Kind switch
            {
                CssTokenKind.Function or CssTokenKind.OpenParen or CssTokenKind.OpenSquare => 1,
                CssTokenKind.CloseParen or CssTokenKind.CloseSquare => -1,
                _ => 0
            };
            before = token;
        }

        return isLink;
    }

    private static bool IsLink(CssToken? before, CssToken token) => before switch
    {
        null or { Kind: CssTokenKind.Comma } => token.IsIdent("a"),
        { Kind: CssTokenKind.Colon } => token.IsIdent("link") || token.IsIdent("visited") || token.IsIdent("any-link"),
        { Kind: CssTokenKind.Delim, Text: "." } => token.Text.StartsWith("MsoHyperlink", StringComparison.OrdinalIgnoreCase),
        { } other => IsCombinator(other) && token.IsIdent("a")
    };

    private static bool IsCombinator(CssToken token) =>
        token.Kind == CssTokenKind.Whitespace || (token.Kind == CssTokenKind.Delim && token.Text is ">" or "+" or "~");

    private static bool IsBalanced(IReadOnlyList<CssToken> tokens)
    {
        var open = new Stack<CssTokenKind>();
        foreach (var token in tokens)
        {
            switch (token.Kind)
            {
                case CssTokenKind.OpenParen or CssTokenKind.Function:
                    open.Push(CssTokenKind.CloseParen);
                    break;
                case CssTokenKind.OpenSquare:
                    open.Push(CssTokenKind.CloseSquare);
                    break;
                case CssTokenKind.CloseParen or CssTokenKind.CloseSquare
                    when !open.TryPop(out var expected) || expected != token.Kind:
                    return false;
            }
        }

        return open.Count == 0;
    }

    // Only ancient browsers run these. They have no meaning in the allowed properties, so nothing is lost.
    private static bool IsScriptWord(string name) =>
        name.Contains("expression", StringComparison.OrdinalIgnoreCase)
        || name.Contains("javascript", StringComparison.OrdinalIgnoreCase)
        || name.Contains("behavior", StringComparison.OrdinalIgnoreCase);

    private static FrozenSet<string> Names(string names) =>
        names.Split(' ').ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>Resolves braces the way a shell does: a-{b,c} stands for a-b and a-c.</summary>
    private static FrozenSet<string> Expand(params string[] lines)
    {
        var pending = new Stack<string>(lines.SelectMany(line => line.Split(' ')));
        var names = new List<string>();
        while (pending.TryPop(out var name))
        {
            var open = name.IndexOf('{', StringComparison.Ordinal);
            if (open < 0)
            {
                names.Add(name);
                continue;
            }

            var close = name.IndexOf('}', open);
            foreach (var choice in name[(open + 1)..close].Split(','))
            {
                pending.Push(name[..open] + choice + name[(close + 1)..]);
            }
        }

        return names.ToFrozenSet(StringComparer.Ordinal);
    }
}
