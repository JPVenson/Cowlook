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
        Assert.Equal(["inbox", "sent", "drafts", "trash", "archive", "junk"], bootstrap.Folders.Select(folder => folder.Role));
        Assert.Equal("stopped", Assert.Single(bootstrap.Accounts).Sync.State);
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

        var message = (await QueryAsync(browser, own.Id))[0].Id;
        foreach (var folderId in new[] { foreign.Id, Guid.CreateVersion7() })
        {
            using var query = await PostAsync(browser, Routes.DevelopmentMessages, new DemoQuery(folderId));
            await query.AssertProblemAsync(404, ProblemCodes.NotFound);
            using var action = await PostAsync(browser, Routes.DevelopmentMessageActions, new DemoMessageAction(folderId, [message], "archive"));
            await action.AssertProblemAsync(404, ProblemCodes.NotFound);
            using var undo = await PostAsync(browser, Routes.DevelopmentUndo, new DemoUndoAction(folderId, "token"));
            await undo.AssertProblemAsync(404, ProblemCodes.NotFound);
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
        var tooMany = string.Join(',', Enumerable.Range(0, 101).Select(_ => $"\"{Guid.CreateVersion7()}\""));
        (string Route, string Body, string[] Pointers)[] cases =
        [
            (Routes.DevelopmentMessages, $$"""{"folderId":"{{id}}","filter":"starred"}""", ["/filter"]),
            (Routes.DevelopmentMessages, $$"""{"folderId":"{{id}}","search":"{{new string('x', 513)}}"}""", ["/search"]),
            (Routes.DevelopmentMessages, "{}", ["/folderId"]),
            (Routes.DevelopmentMessageActions, $$"""{"folderId":"{{id}}","ids":["{{id}}","{{id}}"],"action":"pin"}""", ["/ids"]),
            (Routes.DevelopmentMessageActions, $$"""{"folderId":"{{id}}","ids":[],"action":"pin"}""", ["/ids"]),
            (Routes.DevelopmentMessageActions, $$"""{"folderId":"{{id}}","ids":[{{tooMany}}],"action":"pin"}""", ["/ids"]),
            (Routes.DevelopmentMessageActions, $$"""{"folderId":"{{id}}","ids":["{{id}}"],"action":"send-to-moon"}""", ["/action"]),
            (Routes.DevelopmentUndo, $$"""{"folderId":"{{id}}","undoToken":""}""", ["/undoToken"]),
            (Routes.DevelopmentUndo, $$"""{"folderId":"{{id}}","undoToken":"{{new string('x', 129)}}"}""", ["/undoToken"]),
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
    [InlineData("""{"folderId":"not-an-id"}""")]
    [InlineData("""{"folderId":"01a2b90c-55b1-776f-a079-eca7a107da6b","serach":"typo"}""")]
    public async Task Json_that_is_not_the_model_is_a_bad_request(string body)
    {
        var user = await TestUser.SignInAsync(server);
        using var browser = user.OpenBrowser(server);
        using var response = await browser.PostAsync("api/v1/development/messages/query", HttpAssertions.Json(body), _token);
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

        foreach (var (route, limit) in new[] { (Routes.ClientErrors, 8), (Routes.DevelopmentMessageActions, 16) })
        {
            using var large = await client.PostAsync($"api/v1/{route}",
                HttpAssertions.Json($$"""{"route":"{{new string('x', limit * 1024)}}"}"""), _token);
            await large.AssertProblemAsync(413, ProblemCodes.PayloadTooLarge);
        }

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
    public async Task An_action_moves_messages_updates_the_stored_counts_and_can_be_undone()
    {
        var user = await TestUser.SignInAsync(server);
        using var browser = user.OpenBrowser(server);
        var before = await GetFoldersAsync(browser);
        var (inbox, archive) = (before.Single(folder => folder.Role == "inbox"), before.Single(folder => folder.Role == "archive"));
        var selected = (await QueryAsync(browser, inbox.Id)).Take(2).Select(message => message.Id).ToArray();

        var result = await ApplyAsync(Routes.DevelopmentMessageActions, new DemoMessageAction(inbox.Id, selected, "archive"));
        Assert.Equal(2, result.Changed);
        var moved = await GetFoldersAsync(browser);
        Assert.Equal(inbox.Total - 2, moved.Single(folder => folder.Id == inbox.Id).Total);
        Assert.Equal(archive.Total + 2, moved.Single(folder => folder.Id == archive.Id).Total);
        Assert.DoesNotContain(await QueryAsync(browser, inbox.Id), message => selected.Contains(message.Id));

        Assert.Equal(2, (await ApplyAsync(Routes.DevelopmentUndo, new DemoUndoAction(inbox.Id, result.UndoToken!))).Changed);
        Assert.Equal(before, await GetFoldersAsync(browser));

        // Somebody else's message id changes nothing and is no error (D-121).
        var nothing = await ApplyAsync(Routes.DevelopmentMessageActions, new DemoMessageAction(inbox.Id, [Guid.CreateVersion7()], "trash"));
        Assert.Equal(new DemoMessageActionResult(0), nothing);

        async Task<DemoMessageActionResult> ApplyAsync<T>(string route, T request)
        {
            using var response = await PostAsync(browser, route, request);
            response.EnsureSuccessStatusCode();
            return (await response.Content.ReadFromJsonAsync(Contract.DemoMessageActionResult, _token))!;
        }
    }

    [Fact]
    public async Task The_start_call_carries_a_token_for_everything_that_can_change()
    {
        var user = await TestUser.SignInAsync(server);
        using var browser = user.OpenBrowser(server);
        var before = await ReadStatesAsync();
        Assert.Equal([StateTypes.Account, StateTypes.Settings], before.Principal.Keys.Order(StringComparer.Ordinal));
        var account = Assert.Single(before.Accounts);
        Assert.Equal([StateTypes.Folder, StateTypes.Message], account.Value.Keys.Order(StringComparer.Ordinal));

        using var saved = await browser.PatchAsync("api/v1/settings", HttpAssertions.Json("""{"general":{"language":"de"}}"""), _token);
        saved.EnsureSuccessStatusCode();
        var afterSettings = await ReadStatesAsync();
        Assert.NotEqual(before.Principal[StateTypes.Settings], afterSettings.Principal[StateTypes.Settings]);
        Assert.Equal(before.Principal[StateTypes.Account], afterSettings.Principal[StateTypes.Account]);
        Assert.Equal(account.Value, afterSettings.Accounts[account.Key]);

        var inbox = (await GetFoldersAsync(browser)).Single(folder => folder.Role == "inbox");
        using var action = await PostAsync(browser, Routes.DevelopmentMessageActions,
            new DemoMessageAction(inbox.Id, [(await QueryAsync(browser, inbox.Id))[0].Id], "archive"));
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
        var user = await TestUser.SignInAsync(first);
        using var browser = user.OpenBrowser(first);
        using var saved = await browser.PatchAsync("api/v1/settings", HttpAssertions.Json("""{"general":{"language":"de"}}"""), _token);
        saved.EnsureSuccessStatusCode();
        var before = await GetFoldersAsync(browser);
        var inbox = before.Single(folder => folder.Role == "inbox");
        using var action = await PostAsync(browser, Routes.DevelopmentMessageActions,
            new DemoMessageAction(inbox.Id, [(await QueryAsync(browser, inbox.Id))[0].Id], "trash"));
        action.EnsureSuccessStatusCode();

        await first.DisposeAsync();
        await using var restarted = server.StartAnother(database);
        using var again = user.OpenBrowser(restarted);
        var bootstrap = await again.GetFromJsonAsync("api/v1/bootstrap", Contract.BootstrapResponse, _token);
        Assert.Equal("de", bootstrap!.Settings.Values.General.Language);

        // The fictional messages start afresh, and the stored counts follow them.
        Assert.Equal(before, bootstrap.Folders);
        Assert.Equal(inbox.Total, (await QueryAsync(again, inbox.Id)).Count);
    }

    private async Task<IReadOnlyList<FolderSummary>> GetFoldersAsync(HttpClient browser) =>
        (await browser.GetFromJsonAsync("api/v1/folders", Contract.FolderListResponse, _token))!.Items;

    private async Task<IReadOnlyList<DemoMessage>> QueryAsync(HttpClient browser, Guid folderId)
    {
        using var response = await PostAsync(browser, Routes.DevelopmentMessages, new DemoQuery(folderId));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync(Contract.DemoWindow, _token))!.Items;
    }

    private Task<HttpResponseMessage> PostAsync<T>(HttpClient browser, string route, T request) =>
        browser.PostAsJsonAsync($"{Routes.ApiPrefix}/{route}", request, Contract.Options, _token);

    private sealed class BrokenAccountService : IAccountService
    {
        public const string Message = "Host=secret-db";

        public Task<IReadOnlyList<AccountSummary>> ListAsync(PrincipalScope scope, CancellationToken cancellationToken) =>
            throw new InvalidOperationException(Message);
    }
}
