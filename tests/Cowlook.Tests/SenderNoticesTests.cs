using Cowlook.Client.Core.Services;
using Cowlook.Contracts;
using Xunit;

namespace Cowlook.Tests;

public sealed class SenderNoticesTests
{
    [Theory]
    [InlineData("Ann", null)]
    [InlineData("ann@example.org", null)]
    [InlineData("ANN@EXAMPLE.ORG (Ann)", null)]
    [InlineData("service@bank.example", "service@bank.example")]
    [InlineData("\"Your bank <service@bank.example>\"", "service@bank.example")]
    [InlineData("Ann at home", null)]
    [InlineData("a@b", null)]
    public void An_address_in_the_name_that_is_not_the_real_one_is_noticed(string name, string? expected) =>
        Assert.Equal(expected, SenderNotices.FindNamedAddress(new(name, "ann@example.org")));

    [Theory]
    [InlineData("ann@example.org", null)]
    [InlineData("list@EXAMPLE.org", null)]
    [InlineData("ann@example.com", "ann@example.com")]
    [InlineData("ann@mail.example.org", "ann@mail.example.org")]
    public void Answers_that_go_to_another_domain_are_noticed(string replyTo, string? expected) => Assert.Equal(expected, SenderNotices.FindReplyTo(Detail(replyTo)));

    [Fact]
    public void Somebody_from_none_of_the_own_domains_is_external()
    {
        var options = new SenderOptions([], [], ["example.org", "Example.net"], true, []);
        Assert.False(SenderNotices.IsExternal(new(null, "ann@EXAMPLE.ORG"), options));
        Assert.False(SenderNotices.IsExternal(new(null, "ann@example.net"), options));
        Assert.True(SenderNotices.IsExternal(new(null, "ann@example.org.evil.example"), options));

        // Nobody is a stranger before the own domains are known.
        Assert.False(SenderNotices.IsExternal(new(null, "ann@example.com"), options with { Domains = [] }));
    }

    private static MessageDetail Detail(string replyTo) => new(new(Guid.CreateVersion7(), Guid.Empty, Guid.Empty, Guid.Empty, "mail", "Hello", new("Ann", "ann@example.org"), [], 0,
        DateTimeOffset.UnixEpoch, null, 1, "", false, false, false, false, false, false, "normal", false, false, []), [], [], [], [new(null, replyTo)], null, null, []);
}
