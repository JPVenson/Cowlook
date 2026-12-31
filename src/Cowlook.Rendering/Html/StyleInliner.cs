using AngleSharp.Css;
using AngleSharp.Css.Dom;
using AngleSharp.Css.Parser;
using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using Cowlook.Rendering.Css;
using CssParser = Cowlook.Rendering.Css.CssParser;

namespace Cowlook.Rendering.Html;

/// <summary>
/// Writes the rules of style elements into the elements they apply to. Somebody who writes HTML by hand or takes it from a template works with
/// such rules, but several mail programs ignore them, and the editor of cowlook has no room for them. What depends on the screen or on the
/// pointer cannot stand in an element and is reported as removed.
/// </summary>
internal static class StyleInliner
{
    /// <summary>Selectors times elements. More than that no template needs, and the time for it would be noticed.</summary>
    private const long MaxComparisons = 5_000_000;

    /// <summary>What a rule outside of it does not reach, because somebody else has written it.</summary>
    private const string Quote = ".cowlook-quote";

    public static void Run(IHtmlDocument document, RenderCounter counter)
    {
        var sheets = document.QuerySelectorAll("style").ToList();
        if (sheets.Count == 0)
        {
            return;
        }

        var parser = document.Context.GetService<ICssSelectorParser>() ?? new CssSelectorParser();
        var elements = Dom.Elements(document.Body!).Prepend(document.Body!).Where(element => element.LocalName != "style")
            .Select(element => (Element: element, Quote: element.Closest(Quote))).ToList();
        var found = new Dictionary<IElement, List<Match>>();
        var (order, comparisons, chars) = (0, 0L, 0);
        foreach (var sheet in sheets)
        {
            chars += sheet.TextContent.Length;
            if (sheet.TextContent.Length > RenderPolicy.MaxStyleLength || chars > RenderPolicy.MaxTotalStyleLength)
            {
                Report(counter, "<style>");
                continue;
            }

            var quote = sheet.Closest(Quote);
            foreach (var rule in CssParser.ReadRules(sheet.TextContent, out _))
            {
                if (rule is not CssStyleRule style)
                {
                    Report(counter, "@media");
                    continue;
                }

                foreach (var part in Split(style.Selector))
                {
                    if (!CssPolicy.IsSafeSelector(part) || CssPolicy.IsDynamic(part) || parser.ParseSelector(CssWriter.Write(part)) is not { } selector)
                    {
                        Report(counter, CssWriter.Write(part.Where(token => token.Kind is not (CssTokenKind.AtKeyword or CssTokenKind.Bad))));
                        continue;
                    }

                    comparisons += elements.Count;
                    if (comparisons > MaxComparisons)
                    {
                        Report(counter, "<style>");
                        break;
                    }

                    foreach (var (element, place) in elements)
                    {
                        if (place == quote && selector.Match(element, scope: null))
                        {
                            if (!found.TryGetValue(element, out var matches))
                            {
                                found.Add(element, matches = []);
                            }

                            matches.Add(new(selector.Specificity, order, style.Declarations));
                        }
                    }

                    order++;
                }
            }
        }

        foreach (var (element, matches) in found)
        {
            Write(element, matches);
        }

        Dom.Remove(sheets);
    }

    /// <summary>
    /// The later one of two declarations wins, so the weaker ones are written first: rules by their weight, then what the element said itself,
    /// and what is marked as important last.
    /// </summary>
    private static void Write(IElement element, List<Match> matches)
    {
        var own = CssParser.ReadDeclarations(element.GetAttribute("style") ?? "", out _);
        List<CssDeclaration> all = [.. matches.OrderBy(match => match.Weight).ThenBy(match => match.Order).SelectMany(match => match.Declarations), .. own];
        element.SetAttribute("style", CssWriter.Write(WithoutOverridden([.. all.Where(declaration => !declaration.IsImportant), .. all.Where(declaration => declaration.IsImportant)])
            .Where(declaration => declaration.Value.All(token => token.Kind is not (CssTokenKind.AtKeyword or CssTokenKind.Bad)))));
    }

    /// <summary>Of several declarations with the same name only the last one counts.</summary>
    private static IEnumerable<CssDeclaration> WithoutOverridden(List<CssDeclaration> declarations)
    {
        var last = declarations.Select((declaration, index) => (declaration.Name, index)).GroupBy(entry => entry.Name).ToDictionary(group => group.Key, group => group.Last().index);
        return declarations.Where((declaration, index) => last[declaration.Name] == index);
    }

    private static IEnumerable<IReadOnlyList<CssToken>> Split(IReadOnlyList<CssToken> selectors)
    {
        var (part, depth) = (new List<CssToken>(), 0);
        foreach (var token in selectors)
        {
            depth += token.Kind is CssTokenKind.Function or CssTokenKind.OpenSquare ? 1 : token.Kind is CssTokenKind.CloseParen or CssTokenKind.CloseSquare ? -1 : 0;
            if (token.Kind == CssTokenKind.Comma && depth == 0)
            {
                yield return Trim(part);
                part = [];
            }
            else
            {
                part.Add(token);
            }
        }

        yield return Trim(part);
    }

    private static List<CssToken> Trim(List<CssToken> part) =>
        [.. part.SkipWhile(token => token.Kind == CssTokenKind.Whitespace).Reverse().SkipWhile(token => token.Kind == CssTokenKind.Whitespace).Reverse()];

    private static void Report(RenderCounter counter, string name)
    {
        counter.RemovedStyles++;
        counter.WasReduced = true;
        counter.Note(name);
    }

    private sealed record Match(Priority Weight, int Order, IReadOnlyList<CssDeclaration> Declarations);
}
