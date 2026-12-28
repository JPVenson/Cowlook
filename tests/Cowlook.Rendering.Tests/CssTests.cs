using Cowlook.Rendering.Css;
using Xunit;

namespace Cowlook.Rendering.Tests;

public sealed class CssTests
{
    [Theory]
    [InlineData("\\75 rl(x)", nameof(CssTokenKind.Url), "x")]
    [InlineData("u\\52 L(  'a\\62 c'  )", nameof(CssTokenKind.Url), "abc")]
    [InlineData("url( a\\)b )", nameof(CssTokenKind.Url), "a)b")]
    [InlineData("url(a b)", nameof(CssTokenKind.Bad), "")]
    [InlineData("url('a' b)", nameof(CssTokenKind.Bad), "")]
    [InlineData("url('a')", nameof(CssTokenKind.Url), "a")]
    [InlineData("url(a", nameof(CssTokenKind.Bad), "")]
    [InlineData("'a\\\nb'", nameof(CssTokenKind.String), "ab")]
    [InlineData("'a\nb", nameof(CssTokenKind.Bad), "")]
    [InlineData("'a", nameof(CssTokenKind.Bad), "")]
    [InlineData("\\0", nameof(CssTokenKind.Ident), "\uFFFD")]
    [InlineData("\\110000 x", nameof(CssTokenKind.Ident), "\uFFFDx")]
    [InlineData("--x", nameof(CssTokenKind.Ident), "--x")]
    [InlineData("exp\\72 ession(", nameof(CssTokenKind.Function), "expression")]
    [InlineData("-.5e-3px", nameof(CssTokenKind.Dimension), "-.5e-3")]
    [InlineData("50%", nameof(CssTokenKind.Percentage), "50")]
    [InlineData("#\\66 ff", nameof(CssTokenKind.Hash), "fff")]
    [InlineData("@\\69mport", nameof(CssTokenKind.AtKeyword), "import")]
    [InlineData("/**/ /* x", nameof(CssTokenKind.Whitespace), "")]
    [InlineData("<", nameof(CssTokenKind.Bad), "<")]
    public void Names_are_read_as_a_browser_reads_them(string text, string kind, string value)
    {
        var token = CssTokenizer.Read(text)[0];
        Assert.Equal((kind, value), (token.Kind.ToString(), token.Text));
    }

    [Fact]
    public void What_is_written_reads_the_same_again()
    {
        CssToken[] tokens =
        [
            new(CssTokenKind.Ident, "1a"), new(CssTokenKind.Whitespace), new(CssTokenKind.Ident, "-2"), new(CssTokenKind.Whitespace), new(CssTokenKind.Ident, "-"),
            new(CssTokenKind.Whitespace), new(CssTokenKind.Ident, "a b</style>\n\"'\\"), new(CssTokenKind.Whitespace), new(CssTokenKind.String, "</style>\r\n\"'\\\f\u007F&\u00E4"),
            new(CssTokenKind.Url, "a\")b</style>\\"), new(CssTokenKind.Hash, "a.b"), new(CssTokenKind.Comma, ","), new(CssTokenKind.Dimension, "1.5", "px")
        ];
        var text = CssWriter.Write(tokens);
        Assert.Equal(tokens, CssTokenizer.Read(text));
        Assert.DoesNotContain("<", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("a:b;c:d", "a: b; c: d;")]
    [InlineData("a:b!important;C : d ! IMPORTANT ;", "a: b !important; c: d !important;")]
    [InlineData("a;:b;c:;d:e", "d: e;")]
    [InlineData("a:(b;c:d);e:f", "a: (b;c:d); e: f;")]
    [InlineData("a:b);c:d", "c: d;")]
    [InlineData("a:{b:c};d:e", "d: e;")]
    [InlineData("a:b}c:d", "a: b;")]
    [InlineData("a:rgb(1", "")]
    [InlineData("a\\3b b:c", "a\\3b b: c;")]
    public void Broken_declarations_are_left_out(string text, string expected) =>
        Assert.Equal(expected, CssWriter.Write(CssParser.ReadDeclarations(text, out _)));

    [Theory]
    [InlineData("a{b:c}d{e:f}", "a{b: c;}\nd{e: f;}\n")]
    [InlineData("@import x;a{b:c}", "a{b: c;}\n")]
    [InlineData("@media x{a{b:c}@y{d{e:f}}}g{h:i}", "@media x{a{b: c;}\n}\ng{h: i;}\n")]
    [InlineData("@x{a{b:c}}}d{e:f}", "d{e: f;}\n")]
    [InlineData("a{b:c", "a{b: c;}\n")]
    [InlineData("a", "")]
    [InlineData("}}}", "")]
    public void Rules_are_read_and_unknown_ones_are_left_out(string text, string expected) =>
        Assert.Equal(expected, CssWriter.Write(CssParser.ReadRules(text, out _)));
}
