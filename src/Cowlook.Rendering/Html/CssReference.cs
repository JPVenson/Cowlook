using System.Globalization;
using Cowlook.Rendering.Css;

namespace Cowlook.Rendering.Html;

/// <summary>
/// The placeholder of a remote background: var(--cl-u-3, none). The parent page, or the generated style of cowlook, defines the
/// custom property when the content may load.
/// </summary>
internal static class CssReference
{
    public static string PropertyName(int index) => "--cl-u-" + index.ToString(CultureInfo.InvariantCulture);

    public static IReadOnlyList<CssToken> Write(int index) =>
    [
        new(CssTokenKind.Function, "var"),
        new(CssTokenKind.Ident, PropertyName(index)),
        new(CssTokenKind.Comma, ","),
        new(CssTokenKind.Whitespace),
        new(CssTokenKind.Ident, "none"),
        new(CssTokenKind.CloseParen, ")")
    ];

    /// <summary>Takes the placeholders out of a value, so that the rest can be checked like any other.</summary>
    public static CssDeclaration Without(CssDeclaration declaration, int references)
    {
        var rest = new List<CssToken>();
        for (var i = 0; i < declaration.Value.Count; i++)
        {
            var length = Match(declaration.Value, i, references);
            if (length > 0)
            {
                rest.Add(new(CssTokenKind.Ident, "none"));
                i += length - 1;
            }
            else
            {
                rest.Add(declaration.Value[i]);
            }
        }

        return declaration with { Value = rest };
    }

    private static int Match(IReadOnlyList<CssToken> value, int start, int references)
    {
        if (start + 1 >= value.Count || value[start] is not { Kind: CssTokenKind.Function, Text: "var" }
            || !value[start + 1].Text.StartsWith("--cl-u-", StringComparison.Ordinal)
            || !int.TryParse(value[start + 1].Text.AsSpan(7), NumberStyles.None, CultureInfo.InvariantCulture, out var index)
            || index < 1 || index > references)
        {
            return 0;
        }

        var expected = Write(index);
        return value.Skip(start).Take(expected.Count).SequenceEqual(expected) ? expected.Count : 0;
    }
}
