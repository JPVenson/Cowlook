using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Cowlook.Client.Core;
using Cowlook.Contracts;
using Cowlook.Core;
using Cowlook.Persistence;
using Cowlook.Server;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Cowlook.Tests;

public sealed class ApiTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _app;
    private readonly CowlookDbContext _db;
    private readonly PrincipalScope _owner;
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;

    public ApiTests(WebApplicationFactory<Program> app)
    {
        _app = app;
        _db = app.Services.GetRequiredService<CowlookDbContext>();
        _owner = new(_db.EnsureDevelopmentPrincipal(Guid.NewGuid().ToString("N")));
    }

    private HttpClient Browser(bool signedIn = true, bool withHeaders = true)
    {
        var client = _app.CreateClient(new()
        {
            BaseAddress = new("http://localhost:5000/"),
            AllowAutoRedirect = false
        });
        client.DefaultRequestHeaders.Add("Sec-Fetch-Site", "same-origin");
        if (signedIn)
        {
            var session = _db.CreateSession(_owner.PrincipalId);
            client.DefaultRequestHeaders.Add("Cookie", $"{SessionCookie.Name}={session.Secret}");
        }
        if (withHeaders)
        {
            client.DefaultRequestHeaders.Add("Cowlook-Client", "tests");
            client.DefaultRequestHeaders.Add("Cowlook-Principal", _owner.PrincipalId.ToString("D"));
        }
        return client;
    }

    [Fact]
    public async Task An_expired_browser_gets_a_login_redirect_only_on_pages()
    {
        using var client = Browser(signedIn: false);
        using var page = await client.GetAsync("mail", _token);
        Assert.Equal(HttpStatusCode.Redirect, page.StatusCode);
        Assert.Equal("/login", page.Headers.Location?.OriginalString);
        using var api = await client.GetAsync("api/v1/bootstrap", _token);
        await AssertProblemAsync(api, 401, "unauthenticated");
        using var missing = await client.GetAsync("api/v1/absent", _token);
        await AssertProblemAsync(missing, 404, "not-found");
        using var login = await client.GetAsync("login", _token);
        Assert.Contains("__RequestVerificationToken", await login.Content.ReadAsStringAsync(_token));
        using var attempt = await client.PostAsync("auth/dev-sign-in", new FormUrlEncodedContent([]), _token);
        Assert.Equal(HttpStatusCode.Forbidden, attempt.StatusCode);
    }

    [Fact]
    public async Task The_demo_is_unavailable_outside_development()
    {
        await using var production = _app.WithWebHostBuilder(host => host.UseEnvironment("Production")
            .UseSetting("Cowlook:Hosting:PublicUrl", "https://mail.example"));
        using var client = production.CreateClient();
        using var signIn = await client.PostAsync("auth/dev-sign-in", new FormUrlEncodedContent([]), _token);
        Assert.Equal(HttpStatusCode.NotFound, signIn.StatusCode);
        using var messages = await client.PostAsync("api/v1/development/messages/query", null, _token);
        Assert.Equal(HttpStatusCode.NotFound, messages.StatusCode);
        var login = await client.GetStringAsync("login", _token);
        Assert.DoesNotContain("dev-sign-in", login);
    }

    [Theory]
    [InlineData("cross-site", null)]
    [InlineData("same-site", null)]
    [InlineData(null, null)]
    [InlineData("same-origin", "https://other.example")]
    public async Task Cross_origin_requests_cannot_read_write_or_end_a_session(string? site, string? origin)
    {
        using var client = Browser();
        client.DefaultRequestHeaders.Remove("Sec-Fetch-Site");
        if (site is not null)
        {
            client.DefaultRequestHeaders.Add("Sec-Fetch-Site", site);
        }
        if (origin is not null)
        {
            client.DefaultRequestHeaders.Add("Origin", origin);
        }
        using var read = await client.GetAsync("api/v1/bootstrap", _token);
        await AssertProblemAsync(read, 403, "csrf-rejected");
        using var patch = await client.PatchAsync("api/v1/settings", Json("""{"appearance":{"theme":"dark"}}"""), _token);
        await AssertProblemAsync(patch, 403, "csrf-rejected");
        using var write = await client.PostAsync("api/v1/session/sign-out", null, _token);
        await AssertProblemAsync(write, 403, "csrf-rejected");
        Assert.Empty(_db.GetSettings(_owner).ExplicitValues);
    }

    [Fact]
    public async Task Only_bootstrap_can_omit_the_principal_and_no_endpoint_can_omit_the_client()
    {
        using var client = Browser(withHeaders: false);
        using var noClient = await client.GetAsync("api/v1/bootstrap", _token);
        await AssertProblemAsync(noClient, 403, "csrf-rejected");
        client.DefaultRequestHeaders.Add("Cowlook-Client", "tests");
        using var bootstrap = await client.GetAsync("api/v1/bootstrap", _token);
        bootstrap.EnsureSuccessStatusCode();
        var payload = await bootstrap.Content.ReadAsStringAsync(_token);
        Assert.DoesNotContain("secret", payload, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("password", payload, StringComparison.OrdinalIgnoreCase);
        using var noPrincipal = await client.GetAsync("api/v1/settings", _token);
        await AssertProblemAsync(noPrincipal, 409, "principal-changed");
        client.DefaultRequestHeaders.Add("Cowlook-Principal", Guid.CreateVersion7().ToString());
        using var wrong = await client.PostAsync("api/v1/sessions/actions/end-all", null, _token);
        await AssertProblemAsync(wrong, 409, "principal-changed");
    }

    [Fact]
    public async Task Foreign_folders_and_mixed_account_lists_are_indistinguishable_from_missing_ids()
    {
        using var client = Browser();
        var other = new PrincipalScope(_db.EnsureDevelopmentPrincipal("other"));
        var foreign = _db.GetFolders(other)[0];
        var own = _db.GetFolders(_owner)[0];
        using var mixed = await client.GetAsync($"api/v1/folders?accountId={own.AccountId}&accountId={foreign.AccountId}", _token);
        await AssertProblemAsync(mixed, 404, "not-found");
        foreach (var id in new[] { foreign.Id, Guid.CreateVersion7() })
        {
            using var query = await client.PostAsJsonAsync("api/v1/development/messages/query",
                new DemoQuery(id), ApiJson.Default.DemoQuery, _token);
            await AssertProblemAsync(query, 404, "not-found");
        }
    }

    [Fact]
    public async Task Demo_message_actions_are_scoped_and_validate_the_action_contract()
    {
        using var client = Browser();
        var ownInbox = _db.GetFolders(_owner).Single(folder => folder.Role == "inbox");
        var foreign = new PrincipalScope(_db.EnsureDevelopmentPrincipal("action-foreign"));
        var foreignInbox = _db.GetFolders(foreign).Single(folder => folder.Role == "inbox");
        var coastal = await client.PostAsJsonAsync("api/v1/development/messages/query",
            new DemoQuery(ownInbox.Id, "coastal"), ApiJson.Default.DemoQuery, _token);
        coastal.EnsureSuccessStatusCode();
        var message = Assert.Single((await coastal.Content.ReadFromJsonAsync(ApiJson.Default.DemoWindow, _token))!.Items);

        using var foreignAction = await client.PostAsJsonAsync($"api/v1/{DemoMessageAction.Route}",
            new DemoMessageAction(foreignInbox.Id, [message.Id], "archive"), ApiJson.Default.DemoMessageAction, _token);
        await AssertProblemAsync(foreignAction, 404, "not-found");

        using var invalidAction = await client.PostAsJsonAsync($"api/v1/{DemoMessageAction.Route}",
            new DemoMessageAction(ownInbox.Id, [message.Id], "send-to-moon"), ApiJson.Default.DemoMessageAction, _token);
        await AssertProblemAsync(invalidAction, 400, "validation-failed");

        using var archive = await client.PostAsJsonAsync($"api/v1/{DemoMessageAction.Route}",
            new DemoMessageAction(ownInbox.Id, [message.Id], "archive"), ApiJson.Default.DemoMessageAction, _token);
        archive.EnsureSuccessStatusCode();
        using var remaining = await client.PostAsJsonAsync("api/v1/development/messages/query",
            new DemoQuery(ownInbox.Id, "coastal"), ApiJson.Default.DemoQuery, _token);
        remaining.EnsureSuccessStatusCode();
        Assert.Empty((await remaining.Content.ReadFromJsonAsync(ApiJson.Default.DemoWindow, _token))!.Items);
    }

    [Fact]
    public async Task Demo_bulk_pin_returns_an_undo_token_and_undo_restores_the_scoped_rows()
    {
        using var client = Browser();
        var inbox = _db.GetFolders(_owner).Single(folder => folder.Role == "inbox");
        using var queried = await client.PostAsJsonAsync("api/v1/development/messages/query",
            new DemoQuery(inbox.Id), ApiJson.Default.DemoQuery, _token);
        queried.EnsureSuccessStatusCode();
        var selected = (await queried.Content.ReadFromJsonAsync(ApiJson.Default.DemoWindow, _token))!.Items.Take(2).ToArray();
        Assert.Equal(2, selected.Length);

        using var pinned = await client.PostAsJsonAsync($"api/v1/{DemoMessageAction.Route}",
            new DemoMessageAction(inbox.Id, selected.Select(message => message.Id).ToArray(), "pin"),
            ApiJson.Default.DemoMessageAction, _token);
        pinned.EnsureSuccessStatusCode();
        var result = await pinned.Content.ReadFromJsonAsync(ApiJson.Default.DemoMessageActionResult, _token);
        Assert.Equal(2, result!.Changed);
        Assert.False(string.IsNullOrWhiteSpace(result.UndoToken));

        var foreign = new PrincipalScope(_db.EnsureDevelopmentPrincipal("undo-endpoint-foreign"));
        var foreignInbox = _db.GetFolders(foreign).Single(folder => folder.Role == "inbox");
        using var foreignUndo = await client.PostAsJsonAsync($"api/v1/{DemoUndoAction.Route}",
            new DemoUndoAction(foreignInbox.Id, result.UndoToken!), ApiJson.Default.DemoUndoAction, _token);
        await AssertProblemAsync(foreignUndo, 404, "not-found");

        using var afterPin = await client.PostAsJsonAsync("api/v1/development/messages/query",
            new DemoQuery(inbox.Id), ApiJson.Default.DemoQuery, _token);
        afterPin.EnsureSuccessStatusCode();
        var pinnedRows = (await afterPin.Content.ReadFromJsonAsync(ApiJson.Default.DemoWindow, _token))!.Items;
        Assert.All(selected, message => Assert.Contains(pinnedRows, row => row.Id == message.Id && row.IsPinned));

        using var undone = await client.PostAsJsonAsync($"api/v1/{DemoUndoAction.Route}",
            new DemoUndoAction(inbox.Id, result.UndoToken!), ApiJson.Default.DemoUndoAction, _token);
        undone.EnsureSuccessStatusCode();
        Assert.Equal(2, (await undone.Content.ReadFromJsonAsync(ApiJson.Default.DemoMessageActionResult, _token))!.Changed);
        using var afterUndo = await client.PostAsJsonAsync("api/v1/development/messages/query",
            new DemoQuery(inbox.Id), ApiJson.Default.DemoQuery, _token);
        afterUndo.EnsureSuccessStatusCode();
        var restored = (await afterUndo.Content.ReadFromJsonAsync(ApiJson.Default.DemoWindow, _token))!.Items;
        Assert.All(selected, message => Assert.Contains(restored, row => row.Id == message.Id && !row.IsPinned));
    }

    [Fact]
    public async Task A_patch_is_validated_and_can_only_consume_a_specific_revision_once()
    {
        using var client = Browser();
        using var before = await client.GetAsync("api/v1/settings", _token);
        var tag = Assert.IsType<System.Net.Http.Headers.EntityTagHeaderValue>(before.Headers.ETag);
        client.DefaultRequestHeaders.IfMatch.Add(tag);
        using var malformed = await client.PatchAsync("api/v1/settings", Json("{"), _token);
        await AssertProblemAsync(malformed, 400, "bad-request");
        using var invalid = await client.PatchAsync("api/v1/settings", Json("""{"appearance":{"theme":"dark","bad":0}}"""), _token);
        await AssertProblemAsync(invalid, 400, "validation-failed");
        using var text = await client.PatchAsync("api/v1/settings", new StringContent("{}"), _token);
        await AssertProblemAsync(text, 415, "unsupported-media-type");
        using var updated = await client.PatchAsync("api/v1/settings", Json("""{"appearance":{"theme":"dark"}}"""), _token);
        updated.EnsureSuccessStatusCode();
        Assert.NotEqual(tag, updated.Headers.ETag);
        using var stale = await client.PatchAsync("api/v1/settings", Json("""{"appearance":null}"""), _token);
        await AssertProblemAsync(stale, 412, "state-mismatch");
        Assert.Equal(updated.Headers.ETag, stale.Headers.ETag);
        Assert.Equal("dark", _db.GetSettings(_owner).ExplicitValues["appearance.theme"]);
    }

    [Fact]
    public async Task The_client_reads_scoped_mail_and_sees_saved_preferences_on_a_second_session()
    {
        using var first = Browser(withHeaders: false);
        var left = false;
        using var store = new MailStore(new MailApi(first), () => left = true);
        await store.LoadAsync();
        Assert.True(store.IsReady);
        Assert.Equal(store.Folders.Single(f => f.Role == "inbox").Total, store.Messages.Count);
        await store.SearchAsync("COASTAL", "flagged");
        Assert.True(Assert.Single(store.Messages).IsFlagged);
        await store.SelectFolderAsync(store.Folders.Single(f => f.Role == "trash").Id);
        Assert.NotEmpty(store.Messages);
        await store.SetThemeAsync("dark");
        await store.SetLanguageAsync("de");
        await store.SetDensityAsync("compact");
        using var second = Browser(withHeaders: false);
        using var another = new MailStore(new MailApi(second), () => throw new InvalidOperationException());
        await another.LoadAsync();
        Assert.Equal(("dark", "de", "compact"), (another.Theme, another.Language, another.Density));
        await store.SignOutAsync();
        Assert.True(left);
        Assert.Empty(store.Folders);
        using var check = await first.GetAsync("mail", _token);
        Assert.Equal(HttpStatusCode.Redirect, check.StatusCode);
        using var remaining = await second.GetAsync("mail", _token);
        remaining.EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task Development_message_actions_return_scoped_undo_and_restore_after_a_move()
    {
        using var client = Browser();
        var inbox = _db.GetFolders(_owner).Single(folder => folder.Role == "inbox");
        using var action = await client.PostAsJsonAsync("api/v1/development/messages/actions",
            new DemoMessageAction(inbox.Id, [Guid.CreateVersion7()], "archive"),
            ApiJson.Default.DemoMessageAction, _token);
        // A random id is a valid no-op, but it still exercises the protected endpoint and result shape.
        action.EnsureSuccessStatusCode();
        var result = await action.Content.ReadFromJsonAsync(ApiJson.Default.DemoMessageActionResult, _token);
        Assert.NotNull(result);
        Assert.Equal(0, result.Changed);

        using var query = await client.PostAsJsonAsync("api/v1/development/messages/query",
            new DemoQuery(inbox.Id, "coastal"), ApiJson.Default.DemoQuery, _token);
        var window = await query.Content.ReadFromJsonAsync(ApiJson.Default.DemoWindow, _token);
        var message = Assert.Single(window!.Items);
        using var pin = await client.PostAsJsonAsync("api/v1/development/messages/actions",
            new DemoMessageAction(inbox.Id, [message.Id], "pin"), ApiJson.Default.DemoMessageAction, _token);
        var pinned = await pin.Content.ReadFromJsonAsync(ApiJson.Default.DemoMessageActionResult, _token);
        Assert.Equal(1, pinned!.Changed);
        Assert.NotNull(pinned.UndoToken);

        using var undo = await client.PostAsJsonAsync("api/v1/development/messages/actions/undo",
            new DemoUndoAction(inbox.Id, pinned.UndoToken!), ApiJson.Default.DemoUndoAction, _token);
        var undone = await undo.Content.ReadFromJsonAsync(ApiJson.Default.DemoMessageActionResult, _token);
        Assert.Equal(1, undone!.Changed);
    }

    [Fact]
    public async Task Ending_every_session_revokes_only_the_current_principals_browsers()
    {
        using var first = Browser();
        using var second = Browser();
        var other = _db.CreateSession(_db.EnsureDevelopmentPrincipal("unrelated"));
        using var signOut = await first.PostAsync("api/v1/sessions/actions/end-all", null, _token);
        signOut.EnsureSuccessStatusCode();
        Assert.True(signOut.Headers.Contains("Clear-Site-Data"));
        foreach (var browser in new[] { first, second })
        {
            using var session = await browser.GetAsync("api/v1/session", _token);
            await AssertProblemAsync(session, 401, "unauthenticated");
        }
        Assert.NotNull(_db.FindSession(other.Secret));
    }

    [Fact]
    public async Task A_browser_cannot_read_another_principals_accounts_or_submit_diagnostics_for_them()
    {
        using var client = Browser();
        var other = new PrincipalScope(_db.EnsureDevelopmentPrincipal("another-mailbox"));
        var otherAccount = Assert.Single(_db.GetAccounts(other));
        var payload = await client.GetStringAsync("api/v1/accounts", _token);
        Assert.DoesNotContain(otherAccount.Address, payload);
        Assert.Contains(Assert.Single(_db.GetAccounts(_owner)).Address, payload);
        client.DefaultRequestHeaders.Remove("Cowlook-Principal");
        client.DefaultRequestHeaders.Add("Cowlook-Principal", other.PrincipalId.ToString("D"));
        using var report = await client.PostAsync("api/v1/diagnostics/client-errors", Json("{}"), _token);
        await AssertProblemAsync(report, 409, "principal-changed");
    }

    private static StringContent Json(string json) => new(json, Encoding.UTF8, "application/json");

    private async Task AssertProblemAsync(HttpResponseMessage response, int status, string code)
    {
        Assert.Equal(status, (int)response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.True(response.Headers.Contains("Cowlook-Build"));
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(_token));
        Assert.Equal(code, problem.RootElement.GetProperty("code").GetString());
    }
}
