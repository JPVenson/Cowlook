using System.Globalization;

namespace Cowlook.Rendering.Css;

/// <param name="Text">
/// The decoded name, string or address, the digits of a number, or the character of a delimiter.
/// </param>
/// <param name="Unit">The unit of a dimension.</param>
internal readonly record struct CssToken(CssTokenKind Kind, string Text = "", string Unit = "")
{
    public bool IsDelim(char value) => Kind == CssTokenKind.Delim && Text[0] == value;

    public bool IsIdent(string value) =>
        Kind == CssTokenKind.Ident && Text.Equals(value, StringComparison.OrdinalIgnoreCase);

    public double Number => double.TryParse(Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : double.NaN;
}
