namespace Cowlook.Rendering.Css;

/// <summary>
/// Changes an inline style before the sanitiser sees it, where the sanitiser would otherwise lose something. The result still
/// has to pass it.
/// </summary>
internal static class CssPreparation
{
    /// <summary>
    /// Takes back what an editor did for a dark display: "color: var(--dark, #333)" becomes "color: #333".
    /// </summary>
    public static string FlattenVariables(string style) => Rewrite(style, Flatten);

    /// <summary>
    /// Encodes quotes, parentheses and spaces inside addresses. The sanitiser finds the end of an address by them, also where
    /// the address is a string.
    /// </summary>
    public static string EncodeAddresses(string style) => Rewrite(style, value => [.. value.Select(token =>
        token.Kind == CssTokenKind.Url ? token with { Text = EncodeAddress(token.Text) } : token)]);

    public static string EncodeAddress(string address) => address.Trim().Replace("'", "%27", StringComparison.Ordinal)
        .Replace("\"", "%22", StringComparison.Ordinal).Replace("(", "%28", StringComparison.Ordinal)
        .Replace(")", "%29", StringComparison.Ordinal).Replace(" ", "%20", StringComparison.Ordinal);

    private static string Rewrite(string style, Func<IReadOnlyList<CssToken>, List<CssToken>> change) =>
        CssWriter.Write(CssParser.ReadDeclarations(style, out _)
            .Where(declaration => !declaration.Name.StartsWith("--", StringComparison.Ordinal))
            .Select(declaration => declaration with { Value = change(declaration.Value) })
            .Where(declaration => declaration.Value.Count > 0
                && declaration.Value.All(token => token.Kind is not (CssTokenKind.Bad or CssTokenKind.AtKeyword))));

    /// <summary>Replaces each reference by its fallback. One without a fallback leaves nothing.</summary>
    private static List<CssToken> Flatten(IReadOnlyList<CssToken> value)
    {
        var result = new List<CssToken>();

        // For each open var() the depth of the parentheses around it, to find the one that closes it.
        var open = new Stack<int>();
        var depth = 0;
        for (var i = 0; i < value.Count; i++)
        {
            var token = value[i];
            if (token.Kind == CssTokenKind.Function && token.Text.Equals("var", StringComparison.OrdinalIgnoreCase))
            {
                open.Push(depth);
                while (i + 1 < value.Count && value[i + 1].Kind is CssTokenKind.Whitespace or CssTokenKind.Ident)
                {
                    i++;
                }

                if (i + 1 < value.Count && value[i + 1].Kind == CssTokenKind.Comma)
                {
                    i++;
                }

                continue;
            }

            if (token.Kind == CssTokenKind.CloseParen && open.TryPeek(out var start) && start == depth)
            {
                open.Pop();
                continue;
            }

            depth += token.Kind switch
            {
                CssTokenKind.Function or CssTokenKind.OpenParen => 1,
                CssTokenKind.CloseParen => -1,
                _ => 0
            };
            if (token.Kind != CssTokenKind.Whitespace || (result.Count > 0 && result[^1].Kind != CssTokenKind.Whitespace))
            {
                result.Add(token);
            }
        }

        while (result.Count > 0 && result[^1].Kind == CssTokenKind.Whitespace)
        {
            result.RemoveAt(result.Count - 1);
        }

        return result;
    }
}
