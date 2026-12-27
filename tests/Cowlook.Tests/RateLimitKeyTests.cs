using System.Net;
using Cowlook.Server.Http;
using Xunit;

namespace Cowlook.Tests;

public sealed class RateLimitKeyTests
{
    [Theory]
    [InlineData("203.0.113.7", "203.0.113.7")]
    [InlineData("::ffff:203.0.113.7", "203.0.113.7")]
    [InlineData("2001:db8:1:2:3:4:5:6", "2001:db8:1:2::/64")]
    [InlineData("2001:db8:1:2:ffff::1", "2001:db8:1:2::/64")]
    [InlineData("127.0.0.1", null)]
    [InlineData("::1", null)]
    [InlineData(null, "unknown")]
    public void Clients_are_told_apart_by_what_they_cannot_change_at_will(string? address, string? key) =>
        Assert.Equal(key, RateLimits.KeyOf(address is null ? null : IPAddress.Parse(address)));
}
