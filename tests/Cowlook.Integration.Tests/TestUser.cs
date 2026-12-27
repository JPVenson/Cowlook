using Cowlook.Contracts;
using Cowlook.Core.Identifiers;
using Cowlook.Server.Http;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Cowlook.Integration.Tests;

internal sealed record TestUser(string Name, PrincipalScope Scope, string Secret)
{
    /// <summary>A browser with the cookie of this user. With headers it behaves like the client after its bootstrap call.</summary>
    public HttpClient OpenBrowser(WebApplicationFactory<Program> server, bool withApiHeaders = true)
    {
        var browser = OpenAnonymousBrowser(server);
        browser.DefaultRequestHeaders.Add("Cookie", $"{SessionCookie.Name}={Secret}");
        if (withApiHeaders)
        {
            browser.DefaultRequestHeaders.Add(ApiHeaders.Client, "tests");
            browser.DefaultRequestHeaders.Add(ApiHeaders.Principal, Scope.PrincipalId.Value.ToString("D"));
        }

        return browser;
    }

    public static HttpClient OpenAnonymousBrowser(WebApplicationFactory<Program> server)
    {
        var browser = server.CreateClient(new() { BaseAddress = new("http://localhost:5000/"), AllowAutoRedirect = false });
        browser.DefaultRequestHeaders.Add("Sec-Fetch-Site", "same-origin");
        return browser;
    }
}
