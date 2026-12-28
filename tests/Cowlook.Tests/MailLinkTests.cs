using Cowlook.Client.Core.Services;
using Cowlook.Contracts;
using Xunit;

namespace Cowlook.Tests;

public sealed class MailLinkTests
{
    [Fact]
    public void A_link_fills_in_the_whole_form()
    {
        var link = MailLink.Parse("mailto:ann@example.org,ben%2Btag@example.org?to=cleo@example.org&CC=dana@example.org&bcc=eve@example.org&subject=Gr%C3%BC%C3%9Fe+aus%20Kiel&body=One%0D%0ATwo&body=Three")!;
        Assert.Equal(["ann@example.org", "ben+tag@example.org", "cleo@example.org"], link.To.Select(person => person.Address));
        Assert.Equal(("dana@example.org", "eve@example.org"), (Assert.Single(link.Cc).Address, Assert.Single(link.Bcc).Address));
        Assert.Equal(("Grüße+aus Kiel", "One\r\nTwo\nThree"), (link.Subject, link.Text));
    }

    [Fact]
    public void A_name_may_have_a_comma()
    {
        Assert.Equal([new("Carter, Ben", "ben@example.org"), new MailAddress(null, "ann@example.org")],
            MailLink.Parse("mailto:%22Carter%2C%20Ben%22%20%3Cben%40example.org%3E,ann@example.org")!.To);
    }

    [Theory]
    [InlineData("mailto:")]
    [InlineData("mailto:?")]
    [InlineData("MAILTO:nobody?attach=/etc/passwd&attachment=C:%5Csecret.txt&from=boss@example.org&=x&&subject")]
    public void Nothing_useful_is_an_empty_form(string text) => Assert.Equal((0, 0, 0, null, null), Describe(MailLink.Parse(text)!));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("https://example.org")]
    [InlineData("javascript:alert(1)")]
    public void Another_link_is_none(string? text) => Assert.Null(MailLink.Parse(text));

    [Fact]
    public void A_subject_is_one_line_and_everything_has_a_limit()
    {
        var link = MailLink.Parse($"mailto:{string.Join(',', Enumerable.Range(0, 300).Select(number => $"a{number}@example.org"))}?subject=A%0D%0ABcc:%20b@example.org{new string('x', 2000)}&body={new string('y', 9000)}")!;
        Assert.Equal((100, 998, 4000), (link.To.Count, link.Subject!.Length, link.Text!.Length));
        Assert.StartsWith("A Bcc: b@example.org", link.Subject, StringComparison.Ordinal);
    }

    private static (int, int, int, string?, string?) Describe(MailLink link) => (link.To.Count, link.Cc.Count, link.Bcc.Count, link.Subject, link.Text);
}
