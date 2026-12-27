using Cowlook.Core;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace Cowlook.Tests;

public sealed class ConfigurationTests
{
    [Theory]
    [InlineData("https://user:secret@example.test/")]
    [InlineData("mailto:person@example.test")]
    [InlineData("https://example.test/folder")]
    [InlineData("https://example.test/#fragment")]
    [InlineData("/relative")]
    [InlineData("http://localhost?login=yes")]
    public void Invalid_origins_are_refused_without_echoing_the_value(string url)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["Cowlook:Hosting:PublicUrl"] = url }).Build();
        var error = Assert.Throws<InvalidOperationException>(() => CowlookOptionsValidator.PublicUrl(configuration));
        Assert.Contains("CFG321 Cowlook:Hosting:PublicUrl", error.Message);
        Assert.DoesNotContain(url, error.Message);
    }

    [Theory]
    [InlineData("00:04:59", "01:00:00")]
    [InlineData("7.00:00:00", "1.00:00:00")]
    [InlineData("00:10:00", "30.00:00:01")]
    [InlineData("yesterday", "02:00:00")]
    public void Sessions_cannot_outlive_the_configured_limits(string idle, string absolute)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Cowlook:Session:IdleTimeout"] = idle,
            ["Cowlook:Session:AbsoluteTimeout"] = absolute
        }).Build();
        var error = Assert.Throws<InvalidOperationException>(() => SessionOptions.Read(configuration));
        Assert.Contains("CFG340 Cowlook:Session:", error.Message);
    }
}
