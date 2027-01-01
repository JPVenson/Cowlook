using System.Globalization;
using System.Text.RegularExpressions;

namespace Cowlook.Core.Branding;

/// <summary>
/// All shades cowlook needs of the one colour an operator gives (specs/ui-01, section 3.4). The header shows that colour as it is. Everywhere else
/// it is darkened or lightened as far as needed: text reaches 4.5:1, and what can be clicked reaches 3:1 against the page.
/// </summary>
public sealed partial record BrandPalette
{
    private const double ForText = 4.5, ForShapes = 3, Step = .02;

    private static readonly Rgb White = new(255, 255, 255), Black = new(0, 0, 0);

    // The grounds of app.css: surface, pane, alternate and hovered, and what stands on a selected row: text, muted text and danger.
    private static readonly Rgb[] LightGrounds = [White, new(0xf4, 0xf6, 0xf9), new(0xfa, 0xfb, 0xfd), new(0xf0, 0xf4, 0xf9)];
    private static readonly Rgb[] DarkGrounds = [new(0x24, 0x26, 0x29), new(0x19, 0x1b, 0x1e), new(0x20, 0x22, 0x25), new(0x35, 0x3a, 0x41)];
    private static readonly Rgb[] LightTexts = [new(0x1e, 0x29, 0x39), new(0x53, 0x61, 0x74), new(0xb7, 0x23, 0x40)];
    private static readonly Rgb[] DarkTexts = [new(0xf7, 0xf9, 0xff), new(0xc1, 0xc8, 0xd2), new(0xff, 0x9f, 0xae)];

    private BrandPalette(Rgb color)
    {
        var text = TextOn(color);
        Color = color.ToString();
        OnColor = text.ToString();
        IsLight = text == Black;

        // A hovered button of the header. Its text has to stay readable on the tint too.
        var usual = IsLight ? Black : White;
        Tint = $"{(Contrast(text, color.Mix(usual, .15)) >= ForText ? usual : IsLight ? White : Black)}26";
        Light = CreateShades(color, Black, LightGrounds, LightTexts, White, .13);
        Dark = CreateShades(color, White, DarkGrounds, DarkTexts, new(0x15, 0x17, 0x1a), .46);
    }

    /// <summary>The colour of the operator, unchanged.</summary>
    public string Color { get; }

    /// <summary>Text on <see cref="Color"/>.</summary>
    public string OnColor { get; }

    /// <summary>Whether the text on the colour is black.</summary>
    public bool IsLight { get; }

    /// <summary>Lies on <see cref="Color"/> under what is hovered, as <c>#rrggbbaa</c>.</summary>
    public string Tint { get; }

    public BrandShades Light { get; }
    public BrandShades Dark { get; }

    /// <returns>Null for anything but <c>#rrggbb</c>.</returns>
    public static BrandPalette? TryCreate(string text) => ColorPattern().IsMatch(text) ? new(Rgb.Parse(text)) : null;

    /// <summary>From 1 to 21, as WCAG 2 measures it.</summary>
    public static double Contrast(string one, string other) => Contrast(Rgb.Parse(one), Rgb.Parse(other));

    private static double Contrast(Rgb one, Rgb other) => (Math.Max(one.Luminance, other.Luminance) + .05) / (Math.Min(one.Luminance, other.Luminance) + .05);

    /// <summary>One of the two always reaches 4.58:1.</summary>
    private static Rgb TextOn(Rgb ground) => Contrast(White, ground) >= ForText ? White : Black;

    /// <param name="away">Black or white, whatever is away from the grounds of the theme.</param>
    private static BrandShades CreateShades(Rgb color, Rgb away, Rgb[] grounds, Rgb[] texts, Rgb selectedGround, double selectedShare)
    {
        var fill = Shift(color, away, ForShapes, grounds[..3]);
        var onFill = TextOn(fill);
        var hover = new[] { fill.Mix(Black, .16), fill.Mix(White, .16) }.FirstOrDefault(shade => Contrast(shade, onFill) >= ForText, fill);
        var selected = selectedGround.Mix(fill, selectedShare);
        for (var share = selectedShare; share > 0 && texts.Any(text => Contrast(text, selected) < ForText); share -= Step)
        {
            selected = selectedGround.Mix(fill, share);
        }

        var asText = Shift(color, away, ForText, [.. grounds, selected]);
        return new(fill.ToString(), hover.ToString(), onFill.ToString(), asText.ToString(), asText.Mix(away, .25).ToString(), selected.ToString());
    }

    /// <summary>Goes towards <paramref name="away"/> only as far as the contrast asks for, so that as much as possible is left of the colour.</summary>
    private static Rgb Shift(Rgb color, Rgb away, double contrast, Rgb[] grounds)
    {
        for (var share = 0d; share < 1; share += Step)
        {
            var shade = color.Mix(away, share);
            if (grounds.All(ground => Contrast(shade, ground) >= contrast))
            {
                return shade;
            }
        }

        return away;
    }

    [GeneratedRegex("^#[0-9a-fA-F]{6}\\z")]
    private static partial Regex ColorPattern();

    /// <summary>Whole numbers, so that the contrast is measured of what the browser shows.</summary>
    private readonly record struct Rgb(int R, int G, int B)
    {
        public double Luminance => (.2126 * Linear(R)) + (.7152 * Linear(G)) + (.0722 * Linear(B));

        public static Rgb Parse(string text) => int.Parse(text.AsSpan(1, 6), NumberStyles.HexNumber, CultureInfo.InvariantCulture) is var value
            ? new(value >> 16, (value >> 8) & 255, value & 255) : default;

        public Rgb Mix(Rgb with, double share) => new(Between(R, with.R, share), Between(G, with.G, share), Between(B, with.B, share));

        public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"#{R:x2}{G:x2}{B:x2}");

        private static int Between(int from, int to, double share) => (int)Math.Round(from + ((to - from) * share));

        private static double Linear(int channel) => channel / 255d is var value && value <= .04045 ? value / 12.92 : Math.Pow((value + .055) / 1.055, 2.4);
    }
}
