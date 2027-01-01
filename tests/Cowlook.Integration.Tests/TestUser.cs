using Cowlook.Contracts;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Cowlook.Server.Http;
using Cowlook.Server.Services;
using Cowlook.Server.Services.Groupware;
using Cowlook.Server.Services.Sync;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using MimeKit;

namespace Cowlook.Integration.Tests;

/// <summary>Somebody with a mailbox of their own on the test server.</summary>
internal sealed record TestUser(string Name, PrincipalScope Scope, AccountScope Account, string Secret)
{
    public string Address => $"{Name}@example.test";

    /// <summary>Signs in somebody nobody else in this run is. Their folders are known when this returns.</summary>
    /// <param name="letters">Mail that waits in the inbox, the oldest first.</param>
    public static Task<TestUser> SignInAsync(WebApplicationFactory<Program> server, params MimeMessage[] letters) => SignInAsync(server, NewName(), letters);

    public static string NewName() => Guid.NewGuid().ToString("N");

    /// <summary>The same with a name the server has to know before, for example from its configuration.</summary>
    public static async Task<TestUser> SignInAsync(WebApplicationFactory<Program> server, string name, params MimeMessage[] letters)
    {
        if (letters.Length != 0)
        {
            await MailServer.Current.DeliverAsync($"{name}@example.test", "INBOX", letters);
        }

        var user = await server.Services.InScopeAsync(null, async services =>
        {
            var created = await services.GetRequiredService<IMailboxSignInService>().SignInAsync(
                new($"{name}@example.test", DisplayName: null, "test", $"development-{name}@example.test", MailServer.Password),
                new("test", IsSharedComputer: false), CancellationToken.None);
            var scope = created.Session.Scope;
            var account = (await services.GetRequiredService<IAccountRepository>().ListAsync(scope, CancellationToken.None)).Single();
            return new TestUser(name, scope, account.Scope, created.Secret);
        });
        await user.SynchronizeAsync(server);
        return user;
    }

    /// <summary>Reads every folder that has changed at the mail server, as the engine does it by itself a moment later.</summary>
    public async Task SynchronizeAsync(WebApplicationFactory<Program> server)
    {
        var engine = server.Services.GetRequiredService<IMailboxEngine>();
        do
        {
            await engine.RunAsync(Account, JobPriority.Interactive, async (store, services) =>
            {
                var reader = new FolderReader(Account);
                foreach (var path in await reader.ListAsync(store, services, CancellationToken.None))
                {
                    await reader.ReadAsync(store, services, path, CancellationToken.None);
                }

                while (reader.HasGaps)
                {
                    await reader.ReadOlderAsync(store, services, folderId: null, CancellationToken.None);
                }

                return true;
            }, CancellationToken.None);

            // The engine has a reader of its own. What it began before this one is out of date now and would make a folder incomplete again
            // in the middle of a test, so it looks once more. Its work comes before the last job.
            engine.RequestSync(Account);
        }
        while (await engine.RunAsync(Account, JobPriority.Fill, async (_, services) =>
            (await services.GetRequiredService<IFolderRepository>().ListAsync(Scope, [Account.AccountId], CancellationToken.None)).Any(folder => folder.Cursor is { IsComplete: false }), CancellationToken.None));
    }

    /// <summary>Compares calendars, tasks and contacts with their server, as the engine does it once a minute.</summary>
    public Task SynchronizeCalendarsAsync(WebApplicationFactory<Program> server) =>
        server.Services.GetRequiredService<IGroupwareEngine>().SynchronizeAsync(Account, CancellationToken.None);

    public async Task DeliverAsync(WebApplicationFactory<Program> server, string folder, params MimeMessage[] letters)
    {
        await MailServer.Current.DeliverAsync(Address, folder, letters);
        await SynchronizeAsync(server);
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
