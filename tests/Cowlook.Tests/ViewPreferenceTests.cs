using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Cowlook.Client.Core;
using Cowlook.Contracts;
using Cowlook.Persistence;
using Cowlook.Server;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Cowlook.Tests;

public sealed class ViewPreferenceTests(WebApplicationFactory<Program> app)
    : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;
    private readonly string _name = Guid.NewGuid().ToString("N");

    [Fact]
    public async Task A_store_saves_only_the_changed_field_and_reads_confirmed_values_after_reload()
    {
        using var first = Browser();
        using var store = new MailStore(new MailApi(first), () => Assert.Fail("Unexpected sign-out"));
        await store.LoadAsync();
        Assert.True(store.IsReady);
        Assert.Equal(("hidden", "senderImage", -1, true, "auto"),
            (store.ReadingPosition, store.LeadingElement, store.PreviewLines, store.SenderFirst, store.RowLayout));

        await store.SetReadingPositionAsync("bottom");
        await store.SetLeadingElementAsync("checkbox");
        await store.SetPreviewLinesAsync(0);
        await store.SetSenderFirstAsync(false);
        await store.SetRowLayoutAsync("multiRow");
        await store.SetDensityAsync("compact");

        using var second = Browser();
        using var another = new MailStore(new MailApi(second), () => Assert.Fail("Unexpected sign-out"));
        await another.LoadAsync();
        Assert.True(another.IsReady);
        Assert.Equal(("bottom", "checkbox", 0, false, "multiRow", "compact"),
            (another.ReadingPosition, another.LeadingElement, another.PreviewLines, another.SenderFirst,
                another.RowLayout, another.Density));

        // Independent changes in a second tab must survive a write from a stale tab.
        await another.SetPreviewLinesAsync(2);
        await store.SetLeadingElementAsync("none");
        Assert.Equal(2, store.PreviewLines);
        Assert.Equal("none", store.LeadingElement);
    }

    [Fact]
    public async Task Null_resets_a_leaf_or_a_branch_without_removing_other_choices()
    {
        using var client = Browser(rawCalls: true);
        using var typed = await client.PatchAsJsonAsync("api/v1/settings",
            new ViewSettingsPatch(Mail: new(new(PreviewLines: 1, SenderFirst: false), new("right"))),
            ApiJson.Default.ViewSettingsPatch, _token);
        typed.EnsureSuccessStatusCode();
        var saved = await typed.Content.ReadFromJsonAsync(ApiJson.Default.SettingsDocument, _token);
        Assert.NotNull(saved);
        Assert.Equal(1, saved.Values.Mail.List.PreviewLines);
        Assert.False(saved.Values.Mail.List.SenderFirst);
        Assert.Equal("right", saved.Values.Mail.ReadingPane.Position);
        Assert.Equal(["mail.list.previewLines", "mail.list.senderFirst", "mail.readingPane.position"], saved.ExplicitKeys);

        using var body = Json("""{"mail":{"list":{"previewLines":null},"readingPane":null}}""");
        using var response = await client.PatchAsync("api/v1/settings", body, _token);
        response.EnsureSuccessStatusCode();
        var reset = await response.Content.ReadFromJsonAsync(ApiJson.Default.SettingsDocument, _token);
        Assert.NotNull(reset);
        Assert.Equal(-1, reset.Values.Mail.List.PreviewLines);
        Assert.Equal("hidden", reset.Values.Mail.ReadingPane.Position);
        Assert.False(reset.Values.Mail.List.SenderFirst);
        Assert.Equal("mail.list.senderFirst", Assert.Single(reset.ExplicitKeys));
    }

    [Theory]
    [InlineData("""{"list":{"previewLines":3}}""", "/mail/list/previewLines")]
    [InlineData("""{"list":{"previewLines":-2}}""", "/mail/list/previewLines")]
    [InlineData("""{"list":{"previewLines":"1"}}""", "/mail/list/previewLines")]
    [InlineData("""{"list":{"previewLines":0.5}}""", "/mail/list/previewLines")]
    [InlineData("""{"list":{"senderFirst":"false"}}""", "/mail/list/senderFirst")]
    [InlineData("""{"list":{"senderFirst":0}}""", "/mail/list/senderFirst")]
    [InlineData("""{"list":{"leadingElement":"initials"}}""", "/mail/list/leadingElement")]
    [InlineData("""{"list":{"rowLayout":"wide"}}""", "/mail/list/rowLayout")]
    [InlineData("""{"readingPane":{"position":"left"}}""", "/mail/readingPane/position")]
    public async Task Invalid_preferences_reject_the_entire_patch(string mail, string jsonPath)
    {
        using var client = Browser(rawCalls: true);
        var before = await client.GetFromJsonAsync("api/v1/settings", ApiJson.Default.SettingsDocument, _token);
        Assert.NotNull(before);
        using var body = Json($$"""{"appearance":{"theme":"dark"},"mail":{{mail}}}""");
        using var response = await client.PatchAsync("api/v1/settings", body, _token);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var error = JsonDocument.Parse(await response.Content.ReadAsStringAsync(_token));
        Assert.Equal(jsonPath, error.RootElement.GetProperty("errors")[0].GetProperty("pointer").GetString());
        var after = await client.GetFromJsonAsync("api/v1/settings", ApiJson.Default.SettingsDocument, _token);
        Assert.NotNull(after);
        Assert.Equal(before.Etag, after.Etag);
        Assert.Equal(before.Values, after.Values);
        Assert.Empty(after.ExplicitKeys);
    }

    private HttpClient Browser(bool rawCalls = false)
    {
        var db = app.Services.GetRequiredService<CowlookDbContext>();
        var session = db.CreateSession(db.EnsureDevelopmentPrincipal(_name));
        var client = app.CreateClient();
        client.DefaultRequestHeaders.Add("Sec-Fetch-Site", "same-origin");
        client.DefaultRequestHeaders.Add("Cookie", $"{SessionCookie.Name}={session.Secret}");
        if (rawCalls)
        {
            client.DefaultRequestHeaders.Add("Cowlook-Client", "tests");
            client.DefaultRequestHeaders.Add("Cowlook-Principal", session.Row.PrincipalId.ToString("D"));
        }
        return client;
    }

    private static StringContent Json(string json) => new(json, Encoding.UTF8, "application/json");
}
