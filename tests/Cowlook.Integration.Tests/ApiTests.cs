using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Cowlook.Contracts;
using Cowlook.Core.Identifiers;
using Cowlook.Server.Services;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace Cowlook.Integration.Tests;

/// <summary>What the endpoints do for somebody who is signed in.</summary>
public sealed class ApiTests(CowlookServer server)
{
    private static readonly CowlookJsonContext Contract = CowlookJsonContext.Default;
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Bootstrap_describes_the_mailbox_and_omits_null_members()
    {
        var user = await TestUser.SignInAsync(server);
        using var browser = user.OpenBrowser(server);
        var json = await browser.GetStringAsync("api/v1/bootstrap", _token);
        Assert.DoesNotContain(":null", json);

        var bootstrap = System.Text.Json.JsonSerializer.Deserialize(json, Contract.BootstrapResponse)!;
        Assert.Equal(user.Scope.PrincipalId.Value, bootstrap.Session.Principal.Id);
        Assert.Equal($"{user.Name}@example.test", Assert.Single(bootstrap.Accounts).Address);
        Assert.Equal(["inbox", "drafts", "sent", "archive", "junk", "trash"], bootstrap.Folders.Select(folder => folder.Role));
    }

    [Fact]
    public async Task Foreign_accounts_and_folders_are_indistinguishable_from_missing_ones()
    {
        var (owner, stranger) = (await TestUser.SignInAsync(server), await TestUser.SignInAsync(server));
        using var browser = owner.OpenBrowser(server);
        using var foreignBrowser = stranger.OpenBrowser(server);
        var own = (await GetFoldersAsync(browser))[0];
        var foreign = (await GetFoldersAsync(foreignBrowser))[0];

        using var selected = await browser.GetAsync($"api/v1/folders?accountId={own.AccountId}", _token);
        Assert.Equal(6, (await selected.Content.ReadFromJsonAsync(Contract.FolderListResponse, _token))!.Items.Count);
        foreach (var accountId in new[] { foreign.AccountId, Guid.CreateVersion7() })
        {
            using var mixed = await browser.GetAsync($"api/v1/folders?accountId={own.AccountId}&accountId={accountId}", _token);
            await mixed.AssertProblemAsync(404, ProblemCodes.NotFound);
        }

        foreach (var folderId in new[] { foreign.Id, Guid.CreateVersion7() })
        {
            using var query = await PostAsync(browser, Routes.MessageWindow, new MessageQuery(new([own.Id, folderId])));
            await query.AssertProblemAsync(404, ProblemCodes.NotFound);
        }

        var accounts = await browser.GetStringAsync("api/v1/accounts", _token);
        Assert.Contains(owner.Name, accounts);
        Assert.DoesNotContain(stranger.Name, accounts);
    }

    [Fact]
    public async Task Models_are_validated_before_a_service_sees_them()
    {
        var user = await TestUser.SignInAsync(server);
        using var browser = user.OpenBrowser(server);
        var id = Guid.CreateVersion7();
        var tooMany = string.Join(',', Enumerable.Range(0, 1001).Select(_ => $"\"{Guid.CreateVersion7()}\""));
        (string Route, string Body, string[] Pointers)[] cases =
        [
            (Routes.MessageWindow, "{}", ["/scope"]),
            (Routes.MessageWindow, $$$"""{"scope":{"folderIds":["{{{id}}}"]},"limit":0}""", ["/limit"]),
            (Routes.MessageWindow, $$$"""{"scope":{"folderIds":["{{{id}}}"]},"sort":{"by":"colour"}}""", ["/sort/by"]),
            (Routes.MessageWindow, $$$"""{"scope":{"folderIds":["{{{id}}}"]},"filter":{"text":"{{{new string('x', 513)}}}"}}""", ["/filter/text"]),
            (Routes.MessageWindow, $$$"""{"scope":{"folderIds":["{{{id}}}","{{{id}}}"]}}""", ["/scope/folderIds"]),
            (Routes.MessageList, """{"ids":[]}""", ["/ids"]),
            (Routes.MessageBatch, $$$"""{"target":{"messageIds":["{{{id}}}"]},"action":{"type":"send-to-moon"}}""", ["/action/type"]),
            (Routes.MessageBatch, $$$"""{"target":{"messageIds":[{{{tooMany}}}]},"action":{"type":"archive"}}""", ["/target/messageIds"]),
            (Routes.Folders, $$$"""{"accountId":"{{{id}}}","name":"a/b"}""", ["/name"]),
            (Routes.Folders, $$$"""{"accountId":"{{{id}}}","name":".."}""", ["/name"]),
            (Routes.ClientErrors, """{"durationMs":-1}""", ["/durationMs"])
        ];
        foreach (var (route, body, pointers) in cases)
        {
            using var response = await browser.PostAsync($"api/v1/{route}", HttpAssertions.Json(body), _token);
            Assert.Equal(pointers, (await response.AssertProblemAsync(400, ProblemCodes.ValidationFailed)).Pointers());
        }

        using var query = await browser.GetAsync("api/v1/folders?accountId=mine", _token);
        Assert.Equal(["accountId"], (await query.AssertProblemAsync(400, ProblemCodes.ValidationFailed)).Pointers());
    }

    [Theory]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("")]
    [InlineData("""{"scope":{"folderIds":["not-an-id"]}}""")]
    [InlineData("""{"scope":{"folderIds":["01a2b90c-55b1-776f-a079-eca7a107da6b"]},"serach":"typo"}""")]
    public async Task Json_that_is_not_the_model_is_a_bad_request(string body)
    {
        var user = await TestUser.SignInAsync(server);
        using var browser = user.OpenBrowser(server);
        using var response = await browser.PostAsync("api/v1/messages/query", HttpAssertions.Json(body), _token);
        await response.AssertProblemAsync(400, ProblemCodes.BadRequest);
    }

    [Fact]
    public async Task Only_json_of_a_limited_size_is_read()
    {
        var user = await TestUser.SignInAsync(server);
        using var browser = user.OpenBrowser(server);
        using var text = await browser.PostAsync("api/v1/diagnostics/client-errors", new StringContent("{}"), _token);
        await text.AssertProblemAsync(415, ProblemCodes.UnsupportedMediaType);
        using var accepted = await browser.PostAsync("api/v1/diagnostics/client-errors", HttpAssertions.Json("{}"), _token);
        Assert.Equal(HttpStatusCode.NoContent, accepted.StatusCode);

        // The in-memory test server has no size limit, so this part needs the real one.
        await using var kestrel = server.StartAnother(await server.CreateDatabaseAsync(), null, ("urls", "http://127.0.0.1:0"));
        kestrel.UseKestrel();
        using var client = kestrel.CreateClient();
        using var template = (await TestUser.SignInAsync(kestrel)).OpenBrowser(server);
        foreach (var header in template.DefaultRequestHeaders)
        {
            client.DefaultRequestHeaders.TryAddWithoutValidation(header.Key, header.Value);
        }

        foreach (var (route, limit) in new[] { (Routes.ClientErrors, 8), (Routes.MessageWindow, 32) })
        {
            using var large = await client.PostAsync($"api/v1/{route}",
                HttpAssertions.Json($$"""{"route":"{{new string('x', limit * 1024)}}"}"""), _token);
            await large.AssertProblemAsync(413, ProblemCodes.PayloadTooLarge);
        }

        using var report = await client.PostAsync("reports/csp", new StringContent($$"""{"csp-report":{"document-uri":"{{new string('x', 8 * 1024)}}" } }""", new MediaTypeHeaderValue("application/csp-report")), _token);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, report.StatusCode);

        using var patch = await client.PatchAsync("api/v1/settings",
            HttpAssertions.Json($$"""{"new":"{{new string('x', 64 * 1024)}}"}"""), _token);
        await patch.AssertProblemAsync(413, ProblemCodes.PayloadTooLarge);
    }

    [Fact]
    public async Task A_settings_patch_is_checked_as_a_whole_and_consumes_a_version_once()
    {
        var user = await TestUser.SignInAsync(server);
        using var browser = user.OpenBrowser(server);
        using var before = await browser.GetAsync("api/v1/settings", _token);
        var tag = Assert.IsType<EntityTagHeaderValue>(before.Headers.ETag);
        browser.DefaultRequestHeaders.IfMatch.Add(tag);

        using var malformed = await PatchAsync("{");
        await malformed.AssertProblemAsync(400, ProblemCodes.BadRequest);
        using var invalid = await PatchAsync("""{"appearance":{"theme":"dark","bad":0}}""");
        Assert.Equal(["/appearance/bad"], (await invalid.AssertProblemAsync(400, ProblemCodes.ValidationFailed)).Pointers());

        using var updated = await PatchAsync("""{"appearance":{"theme":"dark"}}""");
        updated.EnsureSuccessStatusCode();
        Assert.NotEqual(tag, updated.Headers.ETag);
        using var stale = await PatchAsync("""{"appearance":null}""");
        var mismatch = await stale.AssertProblemAsync(412, ProblemCodes.StateMismatch);
        Assert.Equal(updated.Headers.ETag, stale.Headers.ETag);
        Assert.Equal(updated.Headers.ETag!.ToString(), mismatch.CurrentEtag);

        var after = await browser.GetFromJsonAsync("api/v1/settings", Contract.SettingsDocument, _token);
        Assert.Equal("dark", after!.Values.Appearance.Theme);
        Assert.Equal(["appearance.theme"], after.ExplicitKeys);

        browser.DefaultRequestHeaders.IfMatch.Clear();
        browser.DefaultRequestHeaders.TryAddWithoutValidation("If-Match", "unquoted");
        using var badHeader = await PatchAsync("{}");
        await badHeader.AssertProblemAsync(400, ProblemCodes.BadRequest);

        Task<HttpResponseMessage> PatchAsync(string json) => browser.PatchAsync("api/v1/settings", HttpAssertions.Json(json), _token);
    }

    [Fact]
    public async Task The_start_call_carries_a_token_for_everything_that_can_change()
    {
        var user = await TestUser.SignInAsync(server, MailServer.Letter("One"));
        await user.SynchronizeCalendarsAsync(server);
        using var browser = user.OpenBrowser(server);
        var before = await ReadStatesAsync();

        // The engine looks at the new mailbox by itself, next to what the test has done. Wait until it has nothing more to tell.
        for (StateVector? earlier = null; earlier is null || !earlier.Accounts.Values.Single().SequenceEqual(before.Accounts.Values.Single());)
        {
            earlier = before;
            await Task.Delay(700, _token);
            before = await ReadStatesAsync();
        }

        Assert.Equal([StateTypes.Account, StateTypes.Settings], before.Principal.Keys.Order(StringComparer.Ordinal));
        var account = Assert.Single(before.Accounts);
        Assert.Equal(
            [
                StateTypes.AddressBook, StateTypes.Calendar, StateTypes.Category, StateTypes.Contact, StateTypes.Draft, StateTypes.Event, StateTypes.Folder, StateTypes.Identity, StateTypes.MailboxSettings,
                StateTypes.Message, StateTypes.Outbox, StateTypes.Reminder, StateTypes.Rules, StateTypes.Task
            ],
            account.Value.Keys.Order(StringComparer.Ordinal));

        using var saved = await browser.PatchAsync("api/v1/settings", HttpAssertions.Json("""{"general":{"language":"de"}}"""), _token);
        saved.EnsureSuccessStatusCode();
        var afterSettings = await ReadStatesAsync();
        Assert.NotEqual(before.Principal[StateTypes.Settings], afterSettings.Principal[StateTypes.Settings]);
        Assert.Equal(before.Principal[StateTypes.Account], afterSettings.Principal[StateTypes.Account]);
        Assert.Equal(account.Value, afterSettings.Accounts[account.Key]);

        var inbox = (await GetFoldersAsync(browser)).Single(folder => folder.Role == "inbox");
        using var action = await PostAsync(browser, Routes.MessageBatch,
            new MessageBatchRequest(new([(await QueryAsync(browser, inbox.Id))[0].Id], SourceFolderId: inbox.Id), new("archive")));
        action.EnsureSuccessStatusCode();
        var afterAction = await ReadStatesAsync();
        Assert.NotEqual(account.Value[StateTypes.Folder], afterAction.Accounts[account.Key][StateTypes.Folder]);
        Assert.Equal(afterSettings.Principal, afterAction.Principal);

        async Task<StateVector> ReadStatesAsync() =>
            (await browser.GetFromJsonAsync("api/v1/bootstrap", Contract.BootstrapResponse, _token))!.States;
    }

    [Fact]
    public async Task An_unexpected_failure_says_nothing_but_where_to_look()
    {
        await using var broken = server.StartAnother(await server.CreateDatabaseAsync()).WithWebHostBuilder(host =>
            host.ConfigureTestServices(services => services.AddScoped<IAccountService, BrokenAccountService>()));
        using var browser = (await TestUser.SignInAsync(broken)).OpenBrowser(broken);
        using var response = await browser.GetAsync("api/v1/accounts", _token);
        await response.AssertProblemAsync(500, ProblemCodes.InternalError);
        Assert.DoesNotContain(BrokenAccountService.Message, await response.Content.ReadAsStringAsync(_token));
        Assert.Equal("DENY", Assert.Single(response.Headers.GetValues("X-Frame-Options")));
    }

    [Fact]
    public async Task Sessions_settings_and_folder_ids_survive_a_restart()
    {
        var database = await server.CreateDatabaseAsync();
        var first = server.StartAnother(database);
        var user = await TestUser.SignInAsync(first, MailServer.Letter("One"), MailServer.Letter("Two"));
        using var browser = user.OpenBrowser(first);
        using var saved = await browser.PatchAsync("api/v1/settings", HttpAssertions.Json("""{"general":{"language":"de"}}"""), _token);
        saved.EnsureSuccessStatusCode();
        var before = await GetFoldersAsync(browser);
        var messages = await QueryAsync(browser, before[0].Id);

        await first.DisposeAsync();
        await using var restarted = server.StartAnother(database);
        using var again = user.OpenBrowser(restarted);
        var bootstrap = await again.GetFromJsonAsync("api/v1/bootstrap", Contract.BootstrapResponse, _token);
        Assert.Equal("de", bootstrap!.Settings.Values.General.Language);

        Assert.Equal(before, bootstrap.Folders);
        Assert.Equal(messages.Select(message => message.Id), (await QueryAsync(again, before[0].Id)).Select(message => message.Id));
    }

    private async Task<IReadOnlyList<FolderSummary>> GetFoldersAsync(HttpClient browser) =>
        (await browser.GetFromJsonAsync("api/v1/folders", Contract.FolderListResponse, _token))!.Items;

    private async Task<IReadOnlyList<MessageSummary>> QueryAsync(HttpClient browser, Guid folderId)
    {
        using var response = await PostAsync(browser, Routes.MessageWindow, new MessageQuery(new([folderId])));
        response.EnsureSuccessStatusCode();
        return [.. (await response.Content.ReadFromJsonAsync(Contract.MessageWindow, _token))!.Items.Select(row => row.Message)];
    }

    private Task<HttpResponseMessage> PostAsync<T>(HttpClient browser, string route, T request) =>
        browser.PostAsJsonAsync($"{Routes.ApiPrefix}/{route}", request, Contract.Options, _token);

    private sealed class BrokenAccountService : IAccountService
    {
        public Task<MailboxStorage> GetStorageAsync(PrincipalScope scope, Guid accountId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task SynchroniseAsync(PrincipalScope scope, Guid accountId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public const string Message = "Host=secret-db";

        public Task<IReadOnlyList<AccountSummary>> ListAsync(PrincipalScope scope, CancellationToken cancellationToken) =>
            throw new InvalidOperationException(Message);
    }
}
