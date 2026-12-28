namespace Cowlook.Rendering.Css;

/// <summary>
/// Puts together what the object model of AngleSharp took apart. It writes "background: red" as eleven declarations, which would
/// push a table with some thousand cells over the output budget, and it splits background-repeat into two properties that no
/// browser knows.
/// </summary>
internal static class CssShorthand
{
    private static readonly string[] Reset =
    [
        "background-image", "background-position-x", "background-position-y", "background-size", "background-repeat-x",
        "background-repeat-y", "background-origin", "background-clip"
    ];

    public static List<CssDeclaration> Collapse(List<CssDeclaration> declarations)
    {
        if (!declarations.Any(declaration => declaration.Name.StartsWith("background-", StringComparison.Ordinal)))
        {
            return declarations;
        }

        var split = declarations.SelectMany(Split).ToList();
        var colour = split.FindIndex(declaration => declaration.Name == "background-color");
        var reset = split.Where(declaration => Reset.Contains(declaration.Name)).ToArray();

        // Only the plain case: one colour, and everything else explicitly at its initial value.
        var isPlain = colour >= 0 && reset.Length == Reset.Length
            && reset.Select(declaration => declaration.Name).Distinct().Count() == Reset.Length
            && reset.All(declaration => declaration.IsImportant == split[colour].IsImportant && IsInitial(declaration))
            && !split.Any(declaration => declaration.Name == "background");
        return isPlain
            ? [.. split.Where(declaration => !reset.Contains(declaration))
                .Select(declaration => declaration.Name == "background-color" ? declaration with { Name = "background" } : declaration)]
            : JoinRepeat(declarations);
    }

    private static IEnumerable<CssDeclaration> Split(CssDeclaration declaration) =>
        declaration.Name is "background-position" or "background-repeat" && IsInitial(declaration)
            ? [declaration with { Name = declaration.Name + "-x" }, declaration with { Name = declaration.Name + "-y" }]
            : [declaration];

    private static List<CssDeclaration> JoinRepeat(List<CssDeclaration> declarations)
    {
        var x = declarations.FindLastIndex(declaration => declaration.Name == "background-repeat-x");
        var y = declarations.FindLastIndex(declaration => declaration.Name == "background-repeat-y");
        if (x < 0 || y < 0)
        {
            return declarations;
        }

        var columns = Layers(declarations[x]);
        var rows = Layers(declarations[y]);
        var isKnown = columns.Length == rows.Length
            && columns.Concat(rows).All(layer => layer is [{ Kind: CssTokenKind.Ident }]);
        var value = columns.Zip(rows).SelectMany((layer, index) => Join(layer.First, layer.Second, isFirst: index == 0)).ToArray();
        return [.. declarations.Select((declaration, index) => index == x && isKnown
                ? declaration with { Name = "background-repeat", Value = value } : declaration)
            .Where(declaration => declaration.Name is not ("background-repeat-x" or "background-repeat-y"))];
    }

    private static CssToken[][] Layers(CssDeclaration declaration)
    {
        var layers = new List<List<CssToken>> { new() };
        foreach (var token in declaration.Value.Where(token => token.Kind != CssTokenKind.Whitespace))
        {
            if (token.Kind == CssTokenKind.Comma)
            {
                layers.Add([]);
            }
            else
            {
                layers[^1].Add(token);
            }
        }

        return [.. layers.Select(layer => layer.ToArray())];
    }

    private static IEnumerable<CssToken> Join(CssToken[] column, CssToken[] row, bool isFirst)
    {
        if (!isFirst)
        {
            yield return new(CssTokenKind.Comma, ",");
            yield return new(CssTokenKind.Whitespace);
        }

        yield return column.FirstOrDefault();
        if (!column.SequenceEqual(row))
        {
            yield return new(CssTokenKind.Whitespace);
            yield return row.FirstOrDefault();
        }
    }

    private static bool IsInitial(CssDeclaration declaration) => declaration.Value is [var value] && value.IsIdent("initial");
}
