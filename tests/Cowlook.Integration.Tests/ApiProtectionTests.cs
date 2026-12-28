using System.Net;
using Cowlook.Contracts;
using Cowlook.Server.Http;
using Xunit;

namespace Cowlook.Integration.Tests;

/// <summary>Who may call the API at all: request filter, sessions and sign-in.</summary>
public sealed class ApiProtectionTests(CowlookServer server)
{
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_visitor_gets_a_login_redirect_only_on_pages()
    {
        using var browser = TestUser.OpenAnonymousBrowser(server);
        using var page = await browser.GetAsync("mail", _token);
        Assert.Equal(HttpStatusCode.Redirect, page.StatusCode);
        Assert.Equal("/login?returnPath=%2Fmail", page.Headers.Location?.OriginalString);

        browser.DefaultRequestHeaders.Add(ApiHeaders.Client, "tests");
        using var api = await browser.GetAsync("api/v1/bootstrap", _token);
        await api.AssertProblemAsync(401, ProblemCodes.Unauthenticated);
        foreach (var route in new[] { "api/v1/absent", "api/v1/session/sign-out" })
        {
            // The second one exists, but not for this method.
            using var missing = await browser.GetAsync(route, _token);
            await missing.AssertProblemAsync(404, ProblemCodes.NotFound);
        }
    }

    [Fact]
    public async Task A_refused_request_learns_nothing_about_the_model()
    {
        using var browser = TestUser.OpenAnonymousBrowser(server);
        browser.DefaultRequestHeaders.Add(ApiHeaders.Client, "tests");
        using var response = await browser.PostAsync("api/v1/messages/query",
            HttpAssertions.Json("""{"filter":"nonsense"}"""), _token);
        await response.AssertProblemAsync(401, ProblemCodes.Unauthenticated);
    }

    [Theory]
    [InlineData("cross-site", null)]
    [InlineData("same-site", null)]
    [InlineData(null, null)]
    [InlineData("same-origin", "https://other.example")]
    public async Task Cross_origin_requests_cannot_read_write_or_end_a_session(string? site, string? origin)
    {
        var user = await TestUser.SignInAsync(server);
        using var attacker = user.OpenBrowser(server);
        attacker.DefaultRequestHeaders.Remove("Sec-Fetch-Site");
        if (site is not null)
        {
            attacker.DefaultRequestHeaders.Add("Sec-Fetch-Site", site);
        }

        if (origin is not null)
        {
            attacker.DefaultRequestHeaders.Add("Origin", origin);
        }

        using var read = await attacker.GetAsync("api/v1/bootstrap", _token);
        await read.AssertProblemAsync(403, ProblemCodes.CsrfRejected);
        using var patch = await attacker.PatchAsync("api/v1/settings",
            HttpAssertions.Json("""{"appearance":{"theme":"dark"}}"""), _token);
        await patch.AssertProblemAsync(403, ProblemCodes.CsrfRejected);
        using var signOut = await attacker.PostAsync("api/v1/session/sign-out", null, _token);
        await signOut.AssertProblemAsync(403, ProblemCodes.CsrfRejected);

        using var browser = user.OpenBrowser(server);
        var settings = await browser.GetStringAsync("api/v1/settings", _token);
        Assert.Contains("\"explicitKeys\":[]", settings);
    }

    [Fact]
    public async Task Only_bootstrap_can_omit_the_principal_and_no_endpoint_can_omit_the_client()
    {
        var user = await TestUser.SignInAsync(server);
        using var browser = user.OpenBrowser(server, withApiHeaders: false);
        using var noClient = await browser.GetAsync("api/v1/bootstrap", _token);
        await noClient.AssertProblemAsync(403, ProblemCodes.CsrfRejected);

        browser.DefaultRequestHeaders.Add(ApiHeaders.Client, "tests");
        var payload = await browser.GetStringAsync("api/v1/bootstrap", _token);
        Assert.DoesNotContain("secret", payload, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("password", payload, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(user.Secret, payload, StringComparison.OrdinalIgnoreCase);

        using var noPrincipal = await browser.GetAsync("api/v1/settings", _token);
        await noPrincipal.AssertProblemAsync(409, ProblemCodes.PrincipalChanged);

        browser.DefaultRequestHeaders.Add(ApiHeaders.Principal, Guid.CreateVersion7().ToString());
        foreach (var route in new[] { "api/v1/bootstrap", "api/v1/settings" })
        {
            using var wrong = await browser.GetAsync(route, _token);
            await wrong.AssertProblemAsync(409, ProblemCodes.PrincipalChanged);
        }
    }

    [Fact]
    public async Task Sign_out_ends_one_browser_and_sign_out_everywhere_all_of_one_person()
    {
        var (user, stranger) = (await TestUser.SignInAsync(server), await TestUser.SignInAsync(server));
        using var other = stranger.OpenBrowser(server);
        using var first = user.OpenBrowser(server);

        using var everywhere = await first.PostAsync("api/v1/sessions/actions/end-all", null, _token);
        everywhere.EnsureSuccessStatusCode();
        Assert.True(everywhere.Headers.Contains("Clear-Site-Data"));
        using var after = await first.GetAsync("api/v1/session", _token);
        Assert.Equal(SignInReasons.SignedOut, (await after.AssertProblemAsync(401, ProblemCodes.Unauthenticated)).Reason);

        using var untouched = await other.GetAsync("api/v1/session", _token);
        untouched.EnsureSuccessStatusCode();
        using var signOut = await other.PostAsync("api/v1/session/sign-out", null, _token);
        Assert.Equal("""{"nextUrl":"/signed-out?reason=signed-out"}""", await signOut.Content.ReadAsStringAsync(_token));
        using var page = await other.GetAsync("mail", _token);
        Assert.Equal(HttpStatusCode.Redirect, page.StatusCode);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_login_form_opens_a_session(bool isSharedComputer)
    {
        using var browser = TestUser.OpenAnonymousBrowser(server);
        using var refused = await browser.PostAsync("auth/dev-sign-in", new FormUrlEncodedContent([]), _token);
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);

        var form = new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = await ReadTokenAsync(browser), ["address"] = $"{Guid.NewGuid():N}@example.test", ["password"] = "wrong"
        };
        using var wrong = await browser.PostAsync("auth/dev-sign-in", new FormUrlEncodedContent(form), _token);
        Assert.Equal("/signed-out?reason=wrong-credentials", wrong.Headers.Location?.OriginalString);
        form["password"] = MailServer.Password;
        if (isSharedComputer)
        {
            form["sharedComputer"] = "on";
        }

        using var response = await browser.PostAsync("auth/dev-sign-in", new FormUrlEncodedContent(form), _token);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var cookie = Assert.Single(response.Headers.GetValues("Set-Cookie"), value => value.StartsWith(SessionCookie.InsecureName, StringComparison.Ordinal));
        Assert.Contains("httponly", cookie);
        Assert.Contains("samesite=lax", cookie);
        Assert.Equal(!isSharedComputer, cookie.Contains("expires=", StringComparison.Ordinal));

        using var page = await browser.GetAsync("mail", _token);
        page.EnsureSuccessStatusCode();
        Assert.Contains("'nonce-", Assert.Single(page.Headers.GetValues("Content-Security-Policy")));
    }

    [Fact]
    public async Task The_password_form_does_not_exist_outside_development()
    {
        await using var production = server.StartAnother(await server.CreateDatabaseAsync(), null, CowlookServer.ProductionSettings);
        using var browser = TestUser.OpenAnonymousBrowser(production);
        browser.DefaultRequestHeaders.Host = "mail.example"; // In production the server answers to no other name.
        using var signIn = await browser.PostAsync("auth/dev-sign-in", new FormUrlEncodedContent([]), _token);
        Assert.Equal(HttpStatusCode.NotFound, signIn.StatusCode);
        Assert.DoesNotContain("dev-sign-in", await browser.GetStringAsync("login", _token));
    }

    internal static async Task<string> ReadTokenAsync(HttpClient browser)
    {
        var page = await browser.GetStringAsync("login", TestContext.Current.CancellationToken);
        const string marker = "name=\"__RequestVerificationToken\" value=\"";
        var start = page.IndexOf(marker, StringComparison.Ordinal) + marker.Length;
        return page[start..page.IndexOf('"', start)];
    }
}
