using Cowlook.Contracts;
using Cowlook.Server.Services.Mail;
using Xunit;

namespace Cowlook.Tests;

public sealed class ListHeadersTests
{
    [Theory]
    [InlineData("<https://example.org/u?x=1>", "List-Unsubscribe=One-Click", "oneClick", null)]
    [InlineData("<https://example.org/u?x=1>", null, "page", "https://example.org/u?x=1")]
    [InlineData("<http://example.org/u>", "List-Unsubscribe=One-Click", null, null)]
    [InlineData("<mailto:leave@example.org>, <https://example.org/u>", "List-Unsubscribe=One-Click", "oneClick", null)]
    [InlineData("<mailto:leave@example.org>, <https://example.org/u>", null, "mail", "leave@example.org")]
    [InlineData("<javascript:alert(1)>", null, null, null)]
    [InlineData("nonsense", null, null, null)]
    [InlineData(null, "List-Unsubscribe=One-Click", null, null)]
    public void Only_safe_ways_out_of_a_list_are_offered(string? targets, string? post, string? kind, string? target)
    {
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (targets is not null)
        {
            headers["List-Unsubscribe"] = targets;
        }

        if (post is not null)
        {
            headers["List-Unsubscribe-Post"] = post;
        }

        var option = ListHeaders.ReadUnsubscribe(headers);
        Assert.Equal((kind, target), (option?.Kind, option?.Target));
    }

    [Theory]
    [InlineData("mail.example.com;\tdkim=pass header.d=a.example header.s=dkim; spf=softfail (mail.example.com: domain of a) smtp.mailfrom=a;\tdmarc=PASS (policy=none) header.from=a.example", "softfail", "pass", "pass")]
    [InlineData("mail.example.com; none", null, null, null)]
    public void The_checks_of_the_own_server_are_read(string results, string? spf, string? dkim, string? dmarc) =>
        Assert.Equal(new(spf, dkim, dmarc), ListHeaders.ReadAuthentication(new Dictionary<string, string> { ["Authentication-Results"] = results }, "mail.example.com"));

    [Fact]
    public void Checks_of_anybody_else_are_none() =>
        Assert.Null(ListHeaders.ReadAuthentication(new Dictionary<string, string> { ["Authentication-Results"] = "mx.elsewhere.example; dmarc=pass" }, "mail.example.com"));

    [Theory]
    [InlineData("mail.example.com; dmarc=fail header.from=bank.example", true)]
    [InlineData("mail.example.com; dmarc=pass header.from=bank.example", false)]
    [InlineData("mx.elsewhere.example; dmarc=fail header.from=bank.example", false)]
    public void Only_the_own_server_can_call_a_sender_forged(string results, bool isForged) =>
        Assert.Equal(isForged, ListHeaders.IsForged(new Dictionary<string, string> { ["Authentication-Results"] = results }, "mail.example.com"));
}
