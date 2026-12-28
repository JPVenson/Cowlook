using System.Collections.Frozen;
using System.Drawing;
using System.Globalization;
using Cowlook.Rendering.Css;

namespace Cowlook.Rendering.Html;

/// <summary>
/// Tells the colours a message chose from the defaults that mail programs write into every message (D-113). Black text and a
/// white background are defaults. A grey line is neither: it is legible on both canvases, and mail programs draw one beside
/// every quote.
/// </summary>
internal static class ColourRule
{
    private static readonly FrozenSet<string> Inherited =
        FrozenSet.Create(StringComparer.OrdinalIgnoreCase, "inherit", "unset", "revert", "revert-layer", "currentcolor");

    private static readonly FrozenSet<string> TextDefaults =
        FrozenSet.Create(StringComparer.OrdinalIgnoreCase, "initial", "windowtext", "canvastext", "text");

    private static readonly FrozenSet<string> BackgroundDefaults =
        FrozenSet.Create(StringComparer.OrdinalIgnoreCase, "initial", "transparent", "none", "window", "canvas");

    /// <param name="isLinkRule">The declaration belongs to a style rule that addresses links only.</param>
    public static ColourFact Classify(CssDeclaration declaration, bool isLinkRule = false)
    {
        var name = declaration.Name;
        if (name == "color")
        {
            return isLinkRule ? ColourFact.Link : ClassifyText(declaration.Value);
        }

        if (name.StartsWith("background", StringComparison.Ordinal))
        {
            return name is "background" or "background-color" or "background-image"
                ? ClassifyBackground(declaration.Value)
                : ColourFact.None;
        }

        return IsLine(name) ? ClassifyLine(declaration.Value) : ColourFact.None;
    }

    /// <summary>Classifies one of the colour attributes of HTML 4.</summary>
    public static ColourFact ClassifyAttribute(string name, string value) => name switch
    {
        _ when string.IsNullOrWhiteSpace(value) => ColourFact.None,
        "link" or "vlink" or "alink" => ColourFact.Link,
        "background" => ColourFact.Own,
        "bgcolor" => ClassifyBackground(ReadAttribute(value)),
        _ => ClassifyText(ReadAttribute(value))
    };

    /// <summary>Writes a colour attribute as the CSS value the sanitiser would write for it. Empty if it is no colour.</summary>
    public static IReadOnlyList<CssToken> ToDeclaration(string attribute) =>
        ReadColours(ReadAttribute(attribute)).FirstOrDefault().Value is { } colour
            ? CssTokenizer.Read(FormattableString.Invariant($"rgba({colour.R}, {colour.G}, {colour.B}, 1)"))
            : [];

    /// <summary>Reads a colour attribute, whose "#" is optional, as a CSS value. Empty if it is none.</summary>
    private static IReadOnlyList<CssToken> ReadAttribute(string value)
    {
        var text = value.Trim();
        var digits = text.TrimStart('#');
        if (digits.Length is 3 or 6 && digits.All(char.IsAsciiHexDigit))
        {
            return [new(CssTokenKind.Hash, digits)];
        }

        return text.Length is > 0 and < 32 && text.All(char.IsAsciiLetter) ? [new(CssTokenKind.Ident, text)] : [];
    }

    /// <summary>A border without its colour, so that the line takes the colour of the text.</summary>
    public static IReadOnlyList<CssToken> WithoutColours(IReadOnlyList<CssToken> value)
    {
        var colours = ReadColours(value).ToArray();
        var rest = value.Where((_, index) => !colours.Any(colour => index >= colour.Start && index < colour.End)).ToList();
        while (rest.Count > 0 && rest[^1].Kind == CssTokenKind.Whitespace)
        {
            rest.RemoveAt(rest.Count - 1);
        }

        return rest;
    }

    private static ColourFact ClassifyText(IReadOnlyList<CssToken> value)
    {
        if (value.Count == 1 && value[0].Kind == CssTokenKind.Ident)
        {
            if (Inherited.Contains(value[0].Text))
            {
                return ColourFact.None;
            }

            if (TextDefaults.Contains(value[0].Text))
            {
                return ColourFact.DefaultText;
            }
        }

        var colours = ReadColours(value).ToArray();
        return colours.Length == 1 && colours[0].Value == Color.FromArgb(0, 0, 0) ? ColourFact.DefaultText : ColourFact.Own;
    }

    private static ColourFact ClassifyBackground(IReadOnlyList<CssToken> value)
    {
        if (value.Count == 1 && value[0].Kind == CssTokenKind.Ident)
        {
            if (Inherited.Contains(value[0].Text))
            {
                return ColourFact.None;
            }

            if (BackgroundDefaults.Contains(value[0].Text))
            {
                return ColourFact.DefaultBackground;
            }
        }

        var colours = ReadColours(value).ToArray();
        return colours.Length == 1 && colours[0].Start == 0 && colours[0].End == value.Count
            && (colours[0].Value is { A: 0 } || colours[0].Value == Color.FromArgb(255, 255, 255))
                ? ColourFact.DefaultBackground
                : ColourFact.Own;
    }

    private static ColourFact ClassifyLine(IReadOnlyList<CssToken> value)
    {
        var result = ColourFact.None;
        foreach (var (_, _, colour) in ReadColours(value))
        {
            if (colour is null or { A: > 0 } && !IsGrey(colour))
            {
                return ColourFact.Own;
            }

            if (colour == Color.FromArgb(0, 0, 0))
            {
                result = ColourFact.DefaultLine;
            }
        }

        return result;
    }

    private static bool IsLine(string name) =>
        (name.StartsWith("border", StringComparison.Ordinal) || name.StartsWith("outline", StringComparison.Ordinal)
            || name.StartsWith("column-rule", StringComparison.Ordinal))
        && !name.EndsWith("-style", StringComparison.Ordinal) && !name.EndsWith("-width", StringComparison.Ordinal)
        && !name.EndsWith("-radius", StringComparison.Ordinal) && !name.EndsWith("-offset", StringComparison.Ordinal)
        && name is not ("border-spacing" or "border-collapse");

    private static bool IsGrey(Color? colour) => colour is { } value && value.R == value.G && value.G == value.B;

    /// <summary>Finds the colours of a value. The colour is null if it is one this method cannot compute.</summary>
    private static IEnumerable<(int Start, int End, Color? Value)> ReadColours(IReadOnlyList<CssToken> value)
    {
        for (var i = 0; i < value.Count; i++)
        {
            var token = value[i];
            if (token.Kind == CssTokenKind.Hash)
            {
                yield return (i, i + 1, ReadHexadecimal(token.Text));
            }
            else if (token.Kind == CssTokenKind.Ident && ReadName(token.Text) is { } named)
            {
                yield return (i, i + 1, named);
            }
            else if (token.Kind == CssTokenKind.Function)
            {
                var end = EndOfFunction(value, i);
                if (token.Text.StartsWith("rgb", StringComparison.OrdinalIgnoreCase))
                {
                    yield return (i, end, ReadRgb(value.Skip(i + 1).Take(end - i - 2).ToArray()));
                }
                else if (!token.Text.Equals("calc", StringComparison.OrdinalIgnoreCase)
                    && !token.Text.Equals("min", StringComparison.OrdinalIgnoreCase)
                    && !token.Text.Equals("max", StringComparison.OrdinalIgnoreCase)
                    && !token.Text.Equals("clamp", StringComparison.OrdinalIgnoreCase))
                {
                    yield return (i, end, null);
                }

                i = end - 1;
            }
        }
    }

    private static int EndOfFunction(IReadOnlyList<CssToken> value, int start)
    {
        var depth = 0;
        for (var i = start; i < value.Count; i++)
        {
            depth += value[i].Kind switch
            {
                CssTokenKind.Function or CssTokenKind.OpenParen => 1,
                CssTokenKind.CloseParen => -1,
                _ => 0
            };
            if (depth == 0)
            {
                return i + 1;
            }
        }

        return value.Count;
    }

    private static Color? ReadHexadecimal(string digits)
    {
        if (digits.Length is not (3 or 4 or 6 or 8) || !digits.All(char.IsAsciiHexDigit))
        {
            return null;
        }

        var full = digits.Length < 6 ? string.Concat(digits.Select(c => new string(c, 2))) : digits;
        var number = uint.Parse(full.Length == 6 ? full + "FF" : full, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return Color.FromArgb((int)(number & 0xFF), (int)(number >> 24), (int)(number >> 16 & 0xFF), (int)(number >> 8 & 0xFF));
    }

    private static Color? ReadRgb(CssToken[] arguments)
    {
        var numbers = arguments.Where(token => token.Kind is CssTokenKind.Number or CssTokenKind.Percentage).ToArray();
        if (numbers.Length is not (3 or 4) || arguments.Any(token => token.Kind is not (CssTokenKind.Number
            or CssTokenKind.Percentage or CssTokenKind.Whitespace or CssTokenKind.Comma) && !token.IsDelim('/')))
        {
            return null;
        }

        var parts = numbers.Select((token, index) => token.Kind == CssTokenKind.Percentage
            ? token.Number * 2.55 : index == 3 ? token.Number * 255 : token.Number);
        var values = parts.Select(part => (int)Math.Clamp(Math.Round(double.IsNaN(part) ? 0 : part), 0, 255)).ToArray();
        return Color.FromArgb(values.Length == 4 ? values[3] : 255, values[0], values[1], values[2]);
    }

    private static Color? ReadName(string name)
    {
        if (name.Equals("transparent", StringComparison.OrdinalIgnoreCase))
        {
            return Color.FromArgb(0, 0, 0, 0);
        }

        if (name.Equals("windowtext", StringComparison.OrdinalIgnoreCase))
        {
            return Color.FromArgb(0, 0, 0);
        }

        // The names of .NET are those of CSS, except for the British spelling of grey.
        var known = Color.FromName(name.Replace("grey", "gray", StringComparison.OrdinalIgnoreCase));
        return known is { IsKnownColor: true, IsSystemColor: false } ? Color.FromArgb(known.A, known.R, known.G, known.B) : null;
    }
}
