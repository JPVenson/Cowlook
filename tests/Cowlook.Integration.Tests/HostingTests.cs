using System.Net;
using System.Net.Http.Json;
using Cowlook.Contracts;
using Cowlook.Server.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Cowlook.Integration.Tests;

/// <summary>What the configuration changes in the running server.</summary>
public sealed class HostingTests(CowlookServer server)
{
    private const string Proxy = "172.30.0.1";
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Behind_a_trusted_proxy_every_client_has_an_allowance_of_its_own()
    {
        await using var instance = await StartBehindAsync(Proxy, ("Cowlook:Hosting:TrustedProxies:0", "172.30.0.0/24"));
        Assert.Equal(30, await CountAcceptedAsync(instance, _ => "203.0.113.7"));
        Assert.Equal(1, await CountAcceptedAsync(instance, _ => "203.0.113.8", attempts: 1));
    }

    [Theory]
    [InlineData("198.51.100.9", "172.30.0.0/24")]
    [InlineData(Proxy, null)]
    public async Task A_client_nobody_trusts_cannot_invent_addresses(string peer, string? trusted)
    {
        await using var instance = await StartBehindAsync(
            peer, trusted is null ? [] : [("Cowlook:Hosting:TrustedProxies:0", trusted)]);
        Assert.Equal(30, await CountAcceptedAsync(instance, attempt => $"203.0.113.{attempt}"));
    }

    [Fact]
    public async Task The_operators_name_help_and_language_reach_the_pages_and_the_client()
    {
        await using var instance = server.StartAnother(await server.CreateDatabaseAsync(), null,
            ("Cowlook:Ui:ProductName", "Example Post"), ("Cowlook:Ui:HelpUrl", "https://help.example/"),
            ("Cowlook:Ui:DefaultCulture", "de"), ("Cowlook:Hosting:MaxUploadSize", "25MiB"));
        using var visitor = TestUser.OpenAnonymousBrowser(instance);
        visitor.DefaultRequestHeaders.Add("Accept-Language", "fr");
        var login = await visitor.GetStringAsync("login", _token);
        Assert.Contains("<title>Example Post</title>", login);
        Assert.Contains("lang=\"de\"", login);

        using var browser = (await TestUser.SignInAsync(instance)).OpenBrowser(instance);
        var session = await browser.GetFromJsonAsync("api/v1/session", CowlookJsonContext.Default.SessionResponse, _token);
        Assert.Equal(("Example Post", "https://help.example/"), (session!.Ui.ProductName, session.Ui.HelpUrl));
        Assert.Equal(["de", "en"], session.Ui.Cultures!);
        Assert.Equal(25 << 20, session.Limits.MaxUploadBytes);
    }

    [Fact]
    public async Task The_colour_and_the_logo_of_an_organisation_reach_every_page_under_the_strict_policy()
    {
        var directory = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, $"branding-{Guid.NewGuid():N}"));
        await File.WriteAllTextAsync(Path.Combine(directory.FullName, "logo.svg"), "<svg xmlns='http://www.w3.org/2000/svg'><script>alert(1)</script></svg>", _token);
        await using var instance = server.StartAnother(await server.CreateDatabaseAsync(), null, ("Cowlook:Ui:BrandColor", "#ffd400"),
            ("Cowlook:Ui:SupportUrl", "mailto:help@example.org"), ("Cowlook:Ui:BrandingDirectory", directory.FullName));
        using var visitor = TestUser.OpenAnonymousBrowser(instance);
        using var login = await visitor.GetAsync("login", _token);
        var page = await login.Content.ReadAsStringAsync(_token);
        Assert.Contains("href=\"mailto:help@example.org\"", page);
        Assert.DoesNotContain("mark.svg\" width", page);
        Assert.Contains("style-src 'self'; img-src 'self';", login.Headers.GetValues("Content-Security-Policy").Single());

        var user = await TestUser.SignInAsync(instance);
        using var browser = user.OpenBrowser(instance);
        var session = (await browser.GetFromJsonAsync("api/v1/session", CowlookJsonContext.Default.SessionResponse, _token))!;
        Assert.Equal(("#ffd400", true, "mailto:help@example.org", null), (session.Ui.BrandColor, session.Ui.IsBrandLight, session.Ui.SupportUrl, session.Ui.DarkLogoUrl));
        Assert.Contains(session.Ui.LogoUrl!, page);
        using var logo = await visitor.GetAsync(session.Ui.LogoUrl, _token);
        Assert.Equal(("image/svg+xml", "nosniff"), (logo.Content.Headers.ContentType?.MediaType, logo.Headers.GetValues("X-Content-Type-Options").Single()));
        var policy = logo.Headers.GetValues("Content-Security-Policy").Single();
        Assert.Contains("default-src 'none'", policy);
        Assert.Contains("sandbox", policy);
        Assert.DoesNotContain("script", policy);
        using var style = await visitor.GetAsync(page.Split("href=\"/branding/colours.css")[1].Split('"')[0] is var version ? $"branding/colours.css{version}" : null, _token);
        Assert.Equal("text/css", style.Content.Headers.ContentType?.MediaType);
        Assert.Contains("background: #ffd400", await style.Content.ReadAsStringAsync(_token));

        // It is the default, and whoever wants another colour keeps it.
        var settings = (await browser.GetFromJsonAsync("api/v1/settings", CowlookJsonContext.Default.SettingsDocument, _token))!;
        Assert.Equal("organisation", settings.Values.Appearance.Accent);
        using var patch = await browser.PatchAsync("api/v1/settings", HttpAssertions.Json("""{"appearance":{"accent":"blue"}}"""), _token);
        Assert.Equal("blue", (await patch.Content.ReadFromJsonAsync(CowlookJsonContext.Default.SettingsDocument, _token))!.Values.Appearance.Accent);
    }

    [Fact]
    public async Task Without_an_organisation_nothing_of_it_is_there()
    {
        using var visitor = TestUser.OpenAnonymousBrowser(server);
        var page = await visitor.GetStringAsync("login", _token);
        Assert.Contains("<img src=\"/mark.svg\" width=\"36\"", page);
        Assert.DoesNotContain("branding", page);
        Assert.DoesNotContain("cl-support", page);

        // Somebody may have chosen the colour before the operator took it away.
        using var browser = (await TestUser.SignInAsync(server)).OpenBrowser(server);
        using var patch = await browser.PatchAsync("api/v1/settings", HttpAssertions.Json("""{"appearance":{"accent":"organisation"}}"""), _token);
        Assert.Equal("blue", (await patch.Content.ReadFromJsonAsync(CowlookJsonContext.Default.SettingsDocument, _token))!.Values.Appearance.Accent);
    }

    [Theory]
    [InlineData("true", false)]
    [InlineData("false", true)]
    public async Task Only_the_development_switch_makes_a_cookie_insecure(string isAllowed, bool isSecure)
    {
        await using var instance = server.StartAnother(
            await server.CreateDatabaseAsync(), null, ("Cowlook:Security:AllowInsecureCookies", isAllowed));
        using var browser = TestUser.OpenAnonymousBrowser(instance);
        using var response = await SignInAsync(browser, await ApiProtectionTests.ReadTokenAsync(browser));
        var cookie = Assert.Single(response.Headers.GetValues("Set-Cookie"), value => value.StartsWith(isSecure ? SessionCookie.Name : $"{SessionCookie.InsecureName}=", StringComparison.Ordinal));
        Assert.Equal(isSecure, cookie.Contains("; secure", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_form_that_was_opened_before_a_restart_still_works()
    {
        var database = await server.CreateDatabaseAsync();
        string token, cookies;
        await using (var first = server.StartAnother(database))
        {
            using var before = first.CreateClient(new() { HandleCookies = false });
            using var page = await before.GetAsync("login", _token);
            cookies = string.Join("; ", page.Headers.GetValues("Set-Cookie").Select(cookie => cookie.Split(';')[0]));
            var html = await page.Content.ReadAsStringAsync(_token);
            token = html.Split("name=\"__RequestVerificationToken\" value=\"")[1].Split('"')[0];
        }

        // The key ring is on disk, so the second server can read what the first one protected.
        await using var second = server.StartAnother(database);
        using var after = second.CreateClient(new() { HandleCookies = false, AllowAutoRedirect = false });
        after.DefaultRequestHeaders.Add("Sec-Fetch-Site", "same-origin");
        after.DefaultRequestHeaders.Add("Cookie", cookies);
        using var response = await SignInAsync(after, token);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
    }

    private Task<HttpResponseMessage> SignInAsync(HttpClient browser, string token) => browser.PostAsync("auth/dev-sign-in",
        new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token, ["address"] = $"{Guid.NewGuid():N}@example.test", ["password"] = MailServer.Password
        }), _token);

    /// <summary>Asks for the login page 31 times unless told otherwise. 30 are allowed in ten minutes.</summary>
    private async Task<int> CountAcceptedAsync(WebApplicationFactory<Program> instance, Func<int, string> clientAddress, int attempts = 31)
    {
        using var browser = TestUser.OpenAnonymousBrowser(instance);
        var accepted = 0;
        for (var attempt = 1; attempt <= attempts; attempt++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "login");
            request.Headers.Add("X-Forwarded-For", clientAddress(attempt));
            using var response = await browser.SendAsync(request, _token);
            accepted += response.StatusCode == HttpStatusCode.OK ? 1 : 0;
        }

        return accepted;
    }

    private async Task<WebApplicationFactory<Program>> StartBehindAsync(string peer, params (string Key, string Value)[] settings) =>
        server.StartAnother(await server.CreateDatabaseAsync(), null, settings).WithWebHostBuilder(host =>
            host.ConfigureTestServices(services => services.AddSingleton<IStartupFilter>(new PeerAddress(IPAddress.Parse(peer)))));

    /// <summary>The test server has no connections, so it is told who is at the other end.</summary>
    private sealed class PeerAddress(IPAddress address) : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => application =>
        {
            application.Use((context, following) =>
            {
                context.Connection.RemoteIpAddress = address;
                return following(context);
            });
            next(application);
        };
    }
}
