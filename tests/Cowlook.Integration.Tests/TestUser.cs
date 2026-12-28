using Cowlook.Contracts;
using Cowlook.Core.Identifiers;
using Cowlook.Server.Http;
using Cowlook.Server.Services;
using Cowlook.Server.Services.Development;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Cowlook.Integration.Tests;

internal sealed record TestUser(string Name, PrincipalScope Scope, string Secret)
{
    /// <summary>Signs in somebody nobody else in this run is.</summary>
    public static async Task<TestUser> SignInAsync(WebApplicationFactory<Program> server)
    {
        var name = Guid.NewGuid().ToString("N");
        return await server.Services.InScopeAsync(null, async services =>
        {
            var scope = await services.GetRequiredService<IPrincipalService>()
                .FindOrCreateAsync(DevelopmentSignInService.IdentityFor(name), CancellationToken.None);
            await services.GetRequiredService<IDevelopmentMailboxService>().PrepareAsync(scope, CancellationToken.None);
            var created = await services.GetRequiredService<ISessionService>()
                .CreateAsync(scope, new("test", IsSharedComputer: false), CancellationToken.None);
            return new TestUser(name, scope, created.Secret);
        });
    }

    /// <summary>The same person in a second browser.</summary>
    public async Task<TestUser> SignInAgainAsync(WebApplicationFactory<Program> server) =>
        this with
        {
            Secret = (await server.Services.InScopeAsync(Scope, services => services.GetRequiredService<ISessionService>()
                .CreateAsync(Scope, new("test", IsSharedComputer: false), CancellationToken.None))).Secret
        };

    /// <summary>A browser with the cookie of this user. With headers it behaves like the client after its bootstrap call.</summary>
    public HttpClient OpenBrowser(WebApplicationFactory<Program> server, bool withApiHeaders = true)
    {
        var browser = OpenAnonymousBrowser(server);
        browser.DefaultRequestHeaders.Add("Cookie", $"{SessionCookie.InsecureName}={Secret}");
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
