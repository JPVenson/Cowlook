using Cowlook.Contracts;
using Cowlook.Core.Branding;
using Xunit;

namespace Cowlook.Tests;

public sealed class BrandPaletteTests
{
    private static readonly string[] LightGrounds = ["#ffffff", "#f4f6f9", "#fafbfd", "#f0f4f9"];
    private static readonly string[] DarkGrounds = ["#242629", "#191b1e", "#202225", "#353a41", "#1b212a"];

    public static TheoryData<string> HardColours =>
    [
        "#ffd400", "#ffff00", "#ffffff", "#000000", "#d9d9d9", "#0000ff", "#ff0000", "#00ff00", "#00ffff", "#ff00ff", "#777777", "#767676", "#1262b0", "#e67e22", "#123456"
    ];

    [Theory]
    [MemberData(nameof(HardColours))]
    public void Text_on_and_in_every_colour_can_be_read(string color)
    {
        var brand = BrandPalette.TryCreate(color)!;
        Assert.Equal(color, brand.Color);
        AssertReadable(brand.OnColor, color);
        foreach (var (shades, grounds, texts) in new[]
        {
            (brand.Light, LightGrounds, new[] { "#1e2939", "#536174", "#b72340" }),
            (brand.Dark, DarkGrounds, ["#f7f9ff", "#c1c8d2", "#ff9fae"])
        })
        {
            AssertReadable(shades.OnFill, shades.Fill, shades.Hover);
            AssertReadable(shades.Text, [.. grounds, shades.Selected]);
            AssertReadable(shades.StrongText, [.. grounds, shades.Selected]);
            Assert.All(texts, text => AssertReadable(text, shades.Selected));
            Assert.True(BrandPalette.Contrast(shades.Fill, grounds[0]) >= 3, $"{shades.Fill} does not stand out");
        }
    }

    [Theory]
    [MemberData(nameof(HardColours))]
    public void A_hovered_button_of_the_header_can_be_read(string color)
    {
        var brand = BrandPalette.TryCreate(color)!;
        var tinted = string.Concat("#", string.Concat(Enumerable.Range(0, 3).Select(channel => (channel * 2) + 1).Select(index =>
        {
            var (ground, tint) = (Convert.ToInt32(color.Substring(index, 2), 16), Convert.ToInt32(brand.Tint.Substring(index, 2), 16));
            return ((int)Math.Round(ground + ((tint - ground) * (0x26 / 255d)))).ToString("x2", System.Globalization.CultureInfo.InvariantCulture);
        })));
        AssertReadable(brand.OnColor, tinted);
    }

    [Fact]
    public void A_colour_that_is_good_as_it_is_stays_as_it_is()
    {
        var brand = BrandPalette.TryCreate("#1262B0")!;
        Assert.Equal(("#1262b0", "#ffffff", false), (brand.Color, brand.OnColor, brand.IsLight));
        Assert.Equal(("#1262b0", "#1262b0"), (brand.Light.Fill, brand.Light.Text));
        Assert.True(BrandPalette.TryCreate("#ffd400")!.IsLight);
    }

    [Theory]
    [InlineData("1262b0")]
    [InlineData("#126")]
    [InlineData("#1262b0ff")]
    [InlineData("#1262b0\n")]
    [InlineData("blue")]
    [InlineData("#12 2b0")]
    public void Anything_else_is_no_colour(string text) => Assert.Null(BrandPalette.TryCreate(text));

    [Theory]
    [InlineData("blue", false, "dark")]
    [InlineData("organisation", false, "dark")]
    [InlineData("organisation", true, "light")]
    [InlineData("teal", true, "dark")]
    public void The_header_shows_the_logo_for_its_ground(string accent, bool isBrandLight, string expected) =>
        Assert.Equal(expected, new UiInfo(LogoUrl: "light", DarkLogoUrl: "dark", IsBrandLight: isBrandLight).FindHeaderLogo(accent));

    private static void AssertReadable(string text, params string[] grounds) =>
        Assert.All(grounds, ground => Assert.True(BrandPalette.Contrast(text, ground) >= 4.5, $"{text} on {ground}: {BrandPalette.Contrast(text, ground):0.00}"));
}
