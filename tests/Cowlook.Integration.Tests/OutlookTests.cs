using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Cowlook.Contracts;
using Cowlook.Core.Credentials;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Mail;
using Cowlook.Persistence;
using Cowlook.Server.Services;
using Cowlook.Server.Services.Operations;
using Cowlook.Server.Services.Sync;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Cowlook.Integration.Tests;

/// <summary>
/// Mailboxes of Outlook.com (architecture/13), against servers that behave as the documentation of Microsoft says. Nothing here has seen the
/// real ones.
/// </summary>
public sealed class OutlookTests(CowlookServer server)
{
    private static readonly CowlookJsonContext Contract = CowlookJsonContext.Default;
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;
    private readonly string _other = $"{Guid.NewGuid():N}@example.test";

    [Fact]
    public async Task Somebody_agrees_at_the_provider_and_the_mailbox_reads_and_sends()
    {
        await server.Mail.DeliverAsync(_other, "INBOX", MailServer.Letter("From Outlook"));
        var user = await TestUser.SignInAsync(server);
        using var browser = user.OpenBrowser(server);
        var offered = (await browser.GetFromJsonAsync("api/v1/back-ends", Contract.LinkableServerList, _token))!.Items.Single(item => item.Id == "outlook");
        Assert.Equal(("Outlook.com", "redirect", false), (offered.Name, offered.SignIn, offered.HasRules));

        var (address, cookie) = await StartAsync(browser);
        Assert.StartsWith(server.Identity.Address + "authorize?", address, StringComparison.Ordinal);
        Assert.Contains("outlook.office.com%2FIMAP.AccessAsUser.All", address, StringComparison.Ordinal);
        Assert.Equal("/mail?linked=ok", await ReturnAsync(browser, server.Identity.Agree(address, _other), cookie));

        var account = (await ListAsync(browser)).Single(account => !account.IsPrimary);
        Assert.Equal((_other, "outlook", "Olive Outlook", false), (account.Address, account.BackendType, account.DisplayName, account.Capabilities.FreeFormFrom));
        await EventuallyAsync(async () => await ReadSubjectsAsync(browser, account.Id, "inbox") is ["From Outlook"]);

        // The server files what it sends by itself and under another id, so one copy is there and not two.
        var draft = await ComposeCalls.CreateAsync(browser, new("new", AccountId: account.Id));
        draft = await ComposeCalls.SaveAsync(browser, draft, ComposeCalls.ContentOf(draft) with { To = [new(null, "ann@example.org")], Subject = "From here", Html = "<p>Hello</p>" });
        await ComposeCalls.WaitAsync(browser, (await ComposeCalls.SendAsync(browser, draft)).Id, Cowlook.Core.Repositories.SendStates.Done);
        Assert.Equal((_other, _other), (server.OutlookSubmission.Received.Single(message => message.From == _other).UserName, _other));
        await EventuallyAsync(async () => await ReadSubjectsAsync(browser, account.Id, "sent") is ["From here"]);
        Assert.Equal(1, await server.Mail.CountAsync(_other, "Sent"));

        // One consent and one token for each service, whatever was done with it. Nothing of it is readable in the store.
        var given = server.Identity.Given.Where(given => given.Address == _other).ToArray();
        Assert.Equal(("authorization_code", 1, 1), (given[0].Grant, given.Count(item => item.Grant == "refresh_token" && item.Scope.Contains("SMTP.Send", StringComparison.Ordinal)),
            given.Count(item => item.Scope.Contains("Calendars.ReadWrite", StringComparison.Ordinal))));
        var secrets = await server.Services.InScopeAsync(user.Scope, services => services.GetRequiredService<CowlookDbContext>().AccountCredentials.Select(row => row.ProtectedSecret).ToListAsync(_token));
        Assert.DoesNotContain("refresh-", System.Text.Encoding.Latin1.GetString(Assert.Single(secrets)), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_way_back_is_open_once_and_only_for_the_one_who_left()
    {
        var user = await TestUser.SignInAsync(server);
        var stranger = await TestUser.SignInAsync(server);
        using var browser = user.OpenBrowser(server);
        using var other = stranger.OpenBrowser(server);
        const string invalid = "/mail?linked=state-invalid";

        var (address, cookie) = await StartAsync(browser);
        var back = server.Identity.Agree(address, _other);
        using (var elsewhere = user.OpenBrowser(server))
        {
            // The same person, but not the browser that left. The way back is used up all the same.
            Assert.Equal(invalid, await ReturnAsync(elsewhere, back, null));
        }

        Assert.Equal(invalid, await ReturnAsync(browser, back, cookie));

        // Somebody sends their own way back to somebody else, who would get a mailbox that is not theirs.
        (address, cookie) = await StartAsync(browser);
        Assert.Equal(invalid, await ReturnAsync(other, server.Identity.Agree(address, _other), cookie));
        using (var anonymous = TestUser.OpenAnonymousBrowser(server))
        {
            Assert.Equal("/login", await ReturnAsync(anonymous, server.Identity.Agree((await StartAsync(browser)).Address, _other), null));
        }

        (address, cookie) = await StartAsync(browser);
        var state = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(new Uri(address).Query)["state"];
        Assert.Equal("/mail?linked=consent-missing", await ReturnAsync(browser, $"http://localhost:5000/auth/link/outlook/callback?error=access_denied&state={state}", cookie));
        Assert.Single(await ListAsync(browser));
        Assert.Single(await ListAsync(other));

        // A password has no business there.
        using var refused = await browser.PostAsJsonAsync("api/v1/accounts", new(Guid.CreateVersion7(), "outlook", _other, "password"), Contract.AccountLinkRequest, _token);
        await refused.AssertProblemAsync(404, ProblemCodes.NotFound);
    }

    [Fact]
    public async Task A_mailbox_that_lets_no_programs_in_is_not_added_and_the_reason_is_named()
    {
        server.OutlookMail.Closed[_other] = true;
        var user = await TestUser.SignInAsync(server);
        using var browser = user.OpenBrowser(server);
        var (address, cookie) = await StartAsync(browser);
        Assert.Equal("/mail?linked=mailbox-closed", await ReturnAsync(browser, server.Identity.Agree(address, _other), cookie));
        Assert.Single(await ListAsync(browser));
    }

    [Fact]
    public async Task A_token_that_ends_early_is_replaced_and_a_consent_that_ends_is_asked_for_again()
    {
        var user = await TestUser.SignInAsync(server);
        using var browser = user.OpenBrowser(server);
        var (address, cookie) = await StartAsync(browser);
        await ReturnAsync(browser, server.Identity.Agree(address, _other), cookie);
        var id = (await ListAsync(browser)).Single(account => !account.IsPrimary).Id;
        await EventuallyAsync(async () => await ReadSubjectsAsync(browser, id, "inbox") is []);
        var engine = server.Services.GetRequiredService<IMailboxEngine>();
        var scope = new AccountScope(user.Scope.PrincipalId, new(id));

        server.Identity.EndAccessTokens(_other);
        await engine.DropAsync(scope);
        await server.Mail.DeliverAsync(_other, "INBOX", MailServer.Letter("After the first token"));
        engine.RequestSync(scope);
        await EventuallyAsync(async () => await ReadSubjectsAsync(browser, id, "inbox") is ["After the first token"]);

        server.Identity.TakeBack(_other);
        await engine.DropAsync(scope);
        engine.RequestSync(scope);
        await EventuallyAsync(async () => (await ListAsync(browser)).Single(account => account.Id == id).Connection is { State: "attentionRequired", Action: "redirect" });

        // Somebody has several mailboxes there and takes the wrong one.
        (address, cookie) = await StartAsync(browser, id);
        Assert.Contains($"login_hint={Uri.EscapeDataString(_other)}", address, StringComparison.Ordinal);
        Assert.Equal("/mail?linked=other-account", await ReturnAsync(browser, server.Identity.Agree(address, $"{Guid.NewGuid():N}@example.test"), cookie));
        (address, cookie) = await StartAsync(browser, id);
        Assert.Equal("/mail?linked=ok", await ReturnAsync(browser, server.Identity.Agree(address, _other), cookie));
        await server.Mail.DeliverAsync(_other, "INBOX", MailServer.Letter("After the second consent"));
        engine.RequestSync(scope);
        await EventuallyAsync(async () => (await ReadSubjectsAsync(browser, id, "inbox")).Count == 2);
        Assert.Equal("active", (await ListAsync(browser)).Single(account => account.Id == id).Connection.State);
    }

    /// <summary>A mailbox has two connections with the same token. The one that comes second must not give up, because the next token is good.</summary>
    [Fact]
    public async Task A_token_the_other_connection_has_found_to_be_over_is_replaced_at_once()
    {
        var user = await TestUser.SignInAsync(server);
        using var browser = user.OpenBrowser(server);
        var (address, cookie) = await StartAsync(browser);
        await ReturnAsync(browser, server.Identity.Agree(address, _other), cookie);
        var scope = new AccountScope(user.Scope.PrincipalId, new((await ListAsync(browser)).Single(account => !account.IsPrimary).Id));
        var refusals = server.Services.GetRequiredService<RefusedCredentials>();

        // With one connection in all it has none that waits for news and could be the first to notice.
        await using var actor = new AccountActor(scope, server.Services.GetRequiredService<IServiceScopeFactory>(), server.Services.GetRequiredService<IMailStoreFactory>(), refusals,
            server.Services.GetRequiredService<StorageGuard>(), new(1, TimeProvider.System), TimeProvider.System, NullLogger<AccountActor>.Instance);
        var known = await FindAsync();
        refusals.Note(known);
        Assert.True(await actor.RunAsync(JobPriority.Command, (store, _) => Task.FromResult(store.IsConnected), _token));
        Assert.NotEqual(known.Password, (await FindAsync()).Password);

        async Task<BackEndCredential> FindAsync() => (await server.Services.InScopeAsync(user.Scope, services => services.GetRequiredService<IBackEndCredentialProvider>().FindAsync(scope, _token)))!;
    }

    private async Task<(string Address, string Cookie)> StartAsync(HttpClient browser, Guid? account = null)
    {
        using var response = await browser.PostAsJsonAsync("api/v1/accounts/actions/authorize", new("outlook", account), Contract.AccountAuthorizeRequest, _token);
        var answer = await ReadAsync(response, Contract.AccountAuthorizeResponse);
        return (answer.RedirectUrl, response.Headers.GetValues("Set-Cookie").Single(value => value.StartsWith("cowlook-link=", StringComparison.Ordinal)).Split(';')[0]);
    }

    /// <returns>Where the browser is sent then.</returns>
    private async Task<string> ReturnAsync(HttpClient browser, string address, string? cookie)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(address).PathAndQuery);
        var known = browser.DefaultRequestHeaders.TryGetValues("Cookie", out var cookies) ? cookies : [];
        if (known.Append(cookie).OfType<string>().ToArray() is { Length: > 0 } all)
        {
            request.Headers.Add("Cookie", string.Join("; ", all));
        }

        using var response = await browser.SendAsync(request, _token);
        Assert.Equal(HttpStatusCode.SeeOther, response.StatusCode);
        return response.Headers.Location!.OriginalString;
    }

    private async Task<IReadOnlyList<AccountSummary>> ListAsync(HttpClient browser) => (await browser.GetFromJsonAsync("api/v1/accounts", Contract.AccountListResponse, _token))!.Items;

    private async Task<IReadOnlyList<string?>> ReadSubjectsAsync(HttpClient browser, Guid account, string role)
    {
        if ((await browser.GetFromJsonAsync("api/v1/folders", Contract.FolderListResponse, _token))!.Items.FirstOrDefault(folder => folder.AccountId == account && folder.Role == role) is not { } folder)
        {
            return ["the folder is not there yet"];
        }

        using var response = await browser.PostAsJsonAsync("api/v1/messages/query", new(new([folder.Id])), Contract.MessageQuery, _token);
        return [.. (await ReadAsync(response, Contract.MessageWindow)).Items.Select(row => row.Message.Subject)];
    }

    private async Task<T> ReadAsync<T>(HttpResponseMessage response, JsonTypeInfo<T> type)
    {
        var text = await response.Content.ReadAsStringAsync(_token);
        Assert.True(response.IsSuccessStatusCode, text);
        return JsonSerializer.Deserialize(text, type)!;
    }

    private static Task EventuallyAsync(Func<Task<bool>> condition) => OutlookAccount.EventuallyAsync(condition);
}
