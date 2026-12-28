using System.Globalization;
using AngleSharp.Dom;
using Cowlook.Rendering.Css;

namespace Cowlook.Rendering.Html;

/// <summary>An image nobody can see exists to report the reader. It is never loaded (10-security, 4.4).</summary>
internal static class TrackerRule
{
    private const double MaxInvisiblePixels = 2;

    public static bool IsTracker(IElement image, StylePass styles) =>
        IsTiny(image.GetAttribute("width")) || IsTiny(image.GetAttribute("height"))
        || styles.InlineOf(image).Any(declaration => declaration.Name is "width" or "height"
            && declaration.Value is [var size] && IsLength(size, MaxInvisiblePixels))
        || IsHidden(image, styles)
        || (image.ParentElement is { } parent && IsHidden(parent, styles));

    private static bool IsTiny(string? attribute) =>
        attribute is not null
        && double.TryParse(attribute.Trim().Replace("px", "", StringComparison.OrdinalIgnoreCase), NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture, out var pixels)
        && pixels <= MaxInvisiblePixels;

    private static bool IsHidden(IElement element, StylePass styles) =>
        element.HasAttribute("hidden")
        || styles.InlineOf(element).Any(declaration => declaration.Value is [var value] && declaration.Name switch
        {
            "display" => value.IsIdent("none"),
            "visibility" => value.IsIdent("hidden") || value.IsIdent("collapse"),
            "opacity" => value is { Kind: CssTokenKind.Number or CssTokenKind.Percentage, Number: 0 },
            "max-width" or "max-height" or "width" or "height" => IsLength(value, 0),
            _ => false
        });

    private static bool IsLength(CssToken value, double limit) =>
        value.Number <= limit
        && (value.Kind == CssTokenKind.Number || (value.Kind == CssTokenKind.Dimension && value.Unit.Equals("px", StringComparison.OrdinalIgnoreCase))
            || (value.Kind is CssTokenKind.Dimension or CssTokenKind.Percentage && value.Number == 0));
}
