using Cowlook.Contracts;
using Cowlook.Core.Sessions;
using Xunit;

namespace Cowlook.Tests;

public sealed class BrowserKindTests
{
    [Theory]
    [InlineData("Mozilla/5.0 (Windows NT 10.0; Win64; x64; rv:140.0) Gecko/20100101 Firefox/140.0", BrowserCodes.Firefox, SystemCodes.Windows)]
    [InlineData("Mozilla/5.0 (X11; Linux x86_64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/140.0.0.0 Safari/537.36", BrowserCodes.Chrome, SystemCodes.Linux)]
    [InlineData("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/140.0.0.0 Safari/537.36 Edg/140.0.0.0", BrowserCodes.Edge, SystemCodes.Windows)]
    [InlineData("Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.5 Safari/605.1.15", BrowserCodes.Safari, SystemCodes.MacOs)]
    [InlineData("Mozilla/5.0 (Linux; Android 10; K) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/140.0.0.0 Mobile Safari/537.36", BrowserCodes.Chrome, SystemCodes.Android)]
    [InlineData("Mozilla/5.0 (Android 15; Mobile; rv:140.0) Gecko/140.0 Firefox/140.0", BrowserCodes.Firefox, SystemCodes.Android)]
    [InlineData("Mozilla/5.0 (iPhone; CPU iPhone OS 18_5 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.5 Mobile/15E148 Safari/604.1", BrowserCodes.Safari, SystemCodes.IPhone)]
    [InlineData("Mozilla/5.0 (iPad; CPU OS 18_5 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) CriOS/140.0.0.0 Mobile/15E148 Safari/604.1", BrowserCodes.Chrome, SystemCodes.IPad)]
    [InlineData("Mozilla/5.0 (iPhone; CPU iPhone OS 18_5 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) FxiOS/140.0 Mobile/15E148 Safari/604.1", BrowserCodes.Firefox, SystemCodes.IPhone)]
    [InlineData("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/140.0.0.0 Safari/537.36 OPR/120.0.0.0", BrowserCodes.Other, SystemCodes.Windows)]
    [InlineData("Mozilla/5.0 (X11; CrOS x86_64 14541.0.0) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/140.0.0.0 Safari/537.36", BrowserCodes.Chrome, SystemCodes.Other)]
    [InlineData("<script>alert(1)</script>", BrowserCodes.Other, SystemCodes.Other)]
    [InlineData("", null, null)]
    [InlineData(null, null, null)]
    public void A_header_becomes_two_known_words(string? userAgent, string? browser, string? system) =>
        Assert.Equal(new(browser, system), BrowserKind.Read(userAgent));
}
