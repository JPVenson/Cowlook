using System.Net;
using Cowlook.Contracts;
using Xunit;

namespace Cowlook.Integration.Tests;

public sealed class RateLimitTests(CowlookServer server)
{
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_person_who_asks_too_often_waits_and_nobody_else_does()
    {
        var (eager, other) = (await TestUser.SignInAsync(server), await TestUser.SignInAsync(server));
        using var browser = eager.OpenBrowser(server);

        // What the request filter refuses does not count, or a foreign page could use up somebody's allowance.
        using var attacker = eager.OpenBrowser(server);
        attacker.DefaultRequestHeaders.Remove("Sec-Fetch-Site");
        for (var count = 0; count < 15; count++)
        {
            using var refused = await ReportAsync(attacker);
            Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        }

        for (var count = 0; count < 10; count++)
        {
            using var accepted = await ReportAsync(browser);
            Assert.Equal(HttpStatusCode.NoContent, accepted.StatusCode);
        }

        using var rejected = await ReportAsync(browser);
        Assert.InRange((await rejected.AssertProblemAsync(429, ProblemCodes.RateLimited)).RetryAfter!.Value, 1, 60);

        // A second browser does not help, another class of endpoint and another person are not affected.
        using var again = (await eager.SignInAgainAsync(server)).OpenBrowser(server);
        using var still = await ReportAsync(again);
        await still.AssertProblemAsync(429, ProblemCodes.RateLimited);
        using var read = await browser.GetAsync("api/v1/settings", _token);
        read.EnsureSuccessStatusCode();
        using var otherBrowser = other.OpenBrowser(server);
        using var unaffected = await ReportAsync(otherBrowser);
        Assert.Equal(HttpStatusCode.NoContent, unaffected.StatusCode);
    }

    [Fact]
    public async Task The_login_page_answers_a_flood_in_words()
    {
        await using var instance = server.StartAnother(await server.CreateDatabaseAsync());
        using var browser = TestUser.OpenAnonymousBrowser(instance);
        browser.DefaultRequestHeaders.Add("Accept-Language", "de");
        for (var count = 0; count < 30; count++)
        {
            using var page = await browser.GetAsync("login", _token);
            Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        }

        using var rejected = await browser.GetAsync("login", _token);
        Assert.Equal(HttpStatusCode.TooManyRequests, rejected.StatusCode);
        Assert.InRange(rejected.Headers.RetryAfter!.Delta!.Value.TotalMinutes, 0, 10);
        Assert.StartsWith("Zu viele Anmeldeversuche", await rejected.Content.ReadAsStringAsync(_token), StringComparison.Ordinal);
        Assert.Equal("DENY", Assert.Single(rejected.Headers.GetValues("X-Frame-Options")));
    }

    private Task<HttpResponseMessage> ReportAsync(HttpClient browser) =>
        browser.PostAsync("api/v1/diagnostics/client-errors", HttpAssertions.Json("{}"), _token);
}
