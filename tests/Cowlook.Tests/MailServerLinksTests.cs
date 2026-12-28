using Cowlook.Contracts;
using Cowlook.Core.Configuration;
using Cowlook.Server.Services;
using Xunit;

namespace Cowlook.Tests;

public sealed class MailServerLinksTests
{
    [Fact]
    public void The_pages_of_mailcow_are_below_its_address_whatever_the_port()
    {
        var links = MailServerLinks.Create(BackEnd("mailcow", "https://mail.example.org:8443/"), "anna+x@example.org");
        Assert.Equal("https://mail.example.org:8443/user#Spamfilter", links.SpamFilter);
        Assert.Equal("https://mail.example.org:8443/quarantine", links.Quarantine);
        Assert.Equal("https://mail.example.org:8443/SOGo/so/anna%2Bx%40example.org/Mail/view", links.LegacyWebmail);
        Assert.Equal("https://mail.example.org:8443/SOGo/so/anna%2Bx%40example.org/Calendar/view", links.LegacyCalendar);
        Assert.Equal("cowlook webmail webmail.example.org", links.AppPasswordName);
    }

    [Fact]
    public void Another_server_has_no_pages_to_offer() => Assert.Equal(new AccountLinks(), MailServerLinks.Create(BackEnd("imap", "https://mail.example.org/"), "anna@example.org"));

    private static BackEndOptions BackEnd(string type, string address) =>
        new("mail", type, "Mail", "mail.example.org", new(address), null, null, new("client", null!, null!, "webmail.example.org"), null!, null!, null!, null!);
}
