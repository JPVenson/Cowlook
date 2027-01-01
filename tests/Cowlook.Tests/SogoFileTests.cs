using System.Text.Json;
using Cowlook.Client.Core.Services;
using Xunit;

namespace Cowlook.Tests;

/// <summary>What the browser takes out of SOGo's settings. They have secrets, which must not leave it.</summary>
public sealed class SogoFileTests
{
    private const string Settings = """
        {"SOGoMailCertificate":"-----BEGIN PRIVATE KEY-----","SOGoTOTPKey":"secret-totp","SOGoSieveFilters":[{"name":"One & only","active":1}],"SOGoTimeZone":"Europe/Berlin",
         "AuxiliaryMailAccounts":[
          {"serverName":"172.22.1.250","password":"secret-own","identities":[{"email":"me@example.org","fullName":"Me","signature":"<b>Me</b>","smtpPassword":"secret-smtp"}]},
          {"serverName":"imap.other.example","userName":"other","password":"secret-other","identities":[{"email":"me@other.example","signature":"Other"}]}]}
        """;

    [Fact]
    public void It_takes_what_is_needed_and_no_secret()
    {
        var picked = SogoFile.Read(Settings)!.Value;
        Assert.Equal(["SOGoSieveFilters", "SOGoTimeZone", "SOGoMailIdentities"], picked.EnumerateObject().Select(member => member.Name));
        Assert.Equal(["me@example.org"], picked.GetProperty("SOGoMailIdentities").EnumerateArray().Select(identity => identity.GetProperty("email").GetString()));
        Assert.DoesNotContain("secret", picked.GetRawText(), StringComparison.Ordinal);
        Assert.DoesNotContain("PRIVATE KEY", picked.GetRawText(), StringComparison.Ordinal);
        Assert.DoesNotContain("other", picked.GetRawText(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void A_page_around_it_does_no_harm()
    {
        var page = $"<html><head></head><body><pre style=\"white-space: pre-wrap;\">{System.Net.WebUtility.HtmlEncode(Settings)}</pre></body></html>";
        Assert.Equal(SogoFile.Read(Settings)!.Value.GetRawText(), SogoFile.Read(page)!.Value.GetRawText());
        Assert.NotNull(SogoFile.Read($"\uFEFF  {Settings}\r\n"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("no settings")]
    [InlineData("}{")]
    [InlineData("""{"half":""")]
    [InlineData("""{"other":{"SOGoSieveFilters":[]}}""")]
    [InlineData("""{"AuxiliaryMailAccounts":[7]}""")]
    [InlineData("""{"AuxiliaryMailAccounts":{"identities":[]}}""")]
    [InlineData("""{"SOGoTimeZone":"UTC"}""")]
    public void Something_else_is_nothing(string text) => Assert.Null(SogoFile.Read(text));

    [Fact]
    public void The_senders_can_also_stand_by_themselves() =>
        Assert.Equal("A", SogoFile.Read("""{"SOGoMailIdentities":[{"email":"a@example.org","signature":"A"},"x"]}""")!.Value.GetProperty("SOGoMailIdentities")[0].GetProperty("signature").GetString());
}
