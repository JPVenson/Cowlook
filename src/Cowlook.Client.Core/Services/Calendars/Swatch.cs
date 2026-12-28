using System.Globalization;

namespace Cowlook.Client.Core.Services.Calendars;

/// <summary>The fifteen colours of calendars, and what is made of any other colour (specs/ui-01, section 4).</summary>
public static class Swatch
{
    private static readonly (string Key, string Color)[] Palette =
    [
        ("burgundy", "#a4262c"), ("red", "#d13438"), ("orange", "#f7630c"), ("yellow", "#fde300"), ("brown", "#8e562e"),
        ("seafoam", "#00cc6a"), ("green", "#107c10"), ("teal", "#038387"), ("cyan", "#0099bc"), ("blue", "#0078d4"),
        ("navy", "#0027b4"), ("purple", "#5c2e91"), ("lilac", "#b146c2"), ("magenta", "#bf0077"), ("platinum", "#69797e")
    ];

    /// <summary>In the order of the menu.</summary>
    public static IReadOnlyList<string> Keys { get; } = [.. Palette.Select(entry => entry.Key)];

    public static string ColorOf(string key) => Palette.First(entry => entry.Key == key).Color;

    /// <summary>The first colour nobody uses yet, so that calendars can be told apart from the start.</summary>
    public static string Suggest(IEnumerable<string> used)
    {
        string[] order = ["blue", "green", "magenta", "teal", "orange", "purple", "burgundy", "cyan", "lilac", "brown", "navy", "seafoam", "red", "platinum", "yellow"];
        var known = used.Select(Match).ToHashSet();
        return ColorOf(order.FirstOrDefault(key => !known.Contains(key)) ?? order[0]);
    }

    /// <summary>Other programs round colours, so a small difference does not count.</summary>
    public static string? Match(string color)
    {
        var wanted = Read(color);
        return Palette.FirstOrDefault(entry => Read(entry.Color) is var known && Math.Abs(known.R - wanted.R) <= 3
            && Math.Abs(known.G - wanted.G) <= 3 && Math.Abs(known.B - wanted.B) <= 3).Key;
    }

    /// <summary>The five roles of a colour that is not in the palette, each with a value for the light and the dark theme.</summary>
    public static string Style(string color)
    {
        var (light, dark) = (Light(Read(color)), Dark(Read(color)));
        string[] names = ["bg", "bg-subtle", "fg", "accent", "stroke"];
        return string.Concat(names.Select((name, index) => $"--cl-swatch-{name}:light-dark({Print(light[index])},{Print(dark[index])});"));
    }

    internal static (double R, double G, double B)[] Light((double R, double G, double B) color)
    {
        var (fill, subtle) = (Mix(color, White, .65), Mix(color, White, .81));
        return [fill, subtle, First([Mix(color, Black, .44), Mix(color, Black, .7)], (0x24, 0x24, 0x24), 4.5, fill, subtle), color,
            First([color, Mix(color, Black, .1), Mix(color, Black, .24), Mix(color, Black, .44)], Mix(color, Black, .7), 3, White, (0xf5, 0xf5, 0xf5))];
    }

    internal static (double R, double G, double B)[] Dark((double R, double G, double B) color)
    {
        (double R, double G, double B)[] texts = [Mix(color, White, .65), Mix(color, White, .81), White];
        var accent = Mix(color, White, .34);
        var stroke = First([accent, Mix(color, White, .65)], Mix(color, White, .81), 3, (0x29, 0x29, 0x29), (0x14, 0x14, 0x14));
        foreach (var (strong, weak) in new[] { (.44, .7), (.7, .84), (.84, .92) })
        {
            var (fill, subtle) = (Mix(color, Black, strong), Mix(color, Black, weak));
            foreach (var text in texts.Where(text => Contrast(text, fill) >= 4.5 && Contrast(text, subtle) >= 4.5))
            {
                return [fill, subtle, text, accent, stroke];
            }
        }

        return [Mix(color, Black, .84), Mix(color, Black, .92), White, accent, stroke];
    }

    internal static double Contrast((double R, double G, double B) one, (double R, double G, double B) other)
    {
        var (light, dark) = (Math.Max(Luminance(one), Luminance(other)), Math.Min(Luminance(one), Luminance(other)));
        return (light + .05) / (dark + .05);
    }

    private static readonly (double R, double G, double B) White = (255, 255, 255);
    private static readonly (double R, double G, double B) Black = (0, 0, 0);

    private static (double R, double G, double B) First(
        IEnumerable<(double R, double G, double B)> candidates, (double R, double G, double B) fallback, double contrast, params (double R, double G, double B)[] grounds) =>
        candidates.Where(candidate => grounds.All(ground => Contrast(candidate, ground) >= contrast)).Append(fallback).First();

    private static double Luminance((double R, double G, double B) color) => (.2126 * Linear(color.R)) + (.7152 * Linear(color.G)) + (.0722 * Linear(color.B));

    private static double Linear(double channel) => channel / 255 is var value && value <= .04045 ? value / 12.92 : Math.Pow((value + .055) / 1.055, 2.4);

    private static (double R, double G, double B) Mix((double R, double G, double B) color, (double R, double G, double B) with, double share) =>
        (color.R + ((with.R - color.R) * share), color.G + ((with.G - color.G) * share), color.B + ((with.B - color.B) * share));

    private static (double R, double G, double B) Read(string color) =>
        color.Length >= 7 && int.TryParse(color.AsSpan(1, 6), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var value)
            ? (value >> 16, (value >> 8) & 255, value & 255) : (0x69, 0x79, 0x7e);

    private static string Print((double R, double G, double B) color) =>
        string.Create(CultureInfo.InvariantCulture, $"#{(int)Math.Round(color.R):x2}{(int)Math.Round(color.G):x2}{(int)Math.Round(color.B):x2}");
}
