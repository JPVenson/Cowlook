using System.Net;
using System.Net.Http.Json;
using System.Net.Security;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;
using Cowlook.Contracts;
using Cowlook.Core.Broker;
using Cowlook.Core.Credentials;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Cowlook.Server.Http;
using Cowlook.Server.Services;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Cowlook.Integration.Tests;

/// <summary>
/// The contract with the real mailcow, which changes every month. Skipped unless somebody asks for them, because they need
/// the test server of WP-004.
/// </summary>
public sealed class RigTests(CowlookServer server)
{
    private static readonly string[] People = ["plain", "tfa", "nosogo", "alias"];

    private readonly CancellationToken _token = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Everybody_signs_in_at_mailcow_reads_mail_with_an_app_password_and_leaves_nothing_behind()
    {
        await using var rig = await RigInstallation.StartAsync(server);

        await Task.WhenAll(People.Select(name => SignInAndLeaveAsync(rig, name)));
    }

    [Fact]
    public async Task The_password_alone_is_not_enough_where_a_second_factor_exists()
    {
        await using var rig = await RigInstallation.StartAsync(server);
        using var browser = TestUser.OpenAnonymousBrowser(rig.Server);
        using var mailcow = new RigBrowser(RigInstallation.CreateHandler());
        var start = await browser.GetAsync("auth/oauth/mailcow/start", _token);
        Assert.Null(await mailcow.ConfirmAsync(start.Headers.Location!, "tfa@rig.test", hasSecondFactor: false));
    }

    [Fact]
    public async Task A_typed_sender_is_decided_by_mailcow_before_and_when_the_message_is_sent()
    {
        await using var rig = await RigInstallation.StartAsync(server);
        var (browser, principal) = await SignInAsync(rig, "domain@rig.test");
        using var _ = browser;
        browser.DefaultRequestHeaders.Add(ApiHeaders.Principal, principal.Value.ToString("D"));
        var account = (await browser.GetFromJsonAsync("api/v1/senders", CowlookJsonContext.Default.SenderOptions, _token))!.Identities[0].AccountId;

        // The administrator has given this mailbox the whole domain. SOGo shows none of these addresses.
        var typed = $"typed-{Guid.NewGuid():N}@rig.test";
        Assert.Equal("allowed", (await CheckAsync(typed)).Verdict);
        Assert.Equal(("denied", "server-refused"), (await CheckAsync("somebody@elsewhere.test") is var refused ? (refused.Verdict, refused.Reason) : default));

        var created = await SendAsync(HttpMethod.Post, "drafts", new("new"), CowlookJsonContext.Default.DraftSeed, CowlookJsonContext.Default.Draft);
        var draft = await SendAsync(HttpMethod.Put, $"drafts/{created.Id}", new(new("Typed Sender", typed), [new(null, "plain@rig.test")], [], [new(null, "domain@rig.test")], "Typed sender", "<p>Hello</p>"),
            CowlookJsonContext.Default.DraftContent, CowlookJsonContext.Default.Draft);
        var item = await SendAsync(HttpMethod.Post, $"drafts/{draft.Id}/actions/send", new(draft.Etag, 0), CowlookJsonContext.Default.SendRequest, CowlookJsonContext.Default.OutboxItem);
        for (var attempt = 0; attempt < 150 && item.State is not ("done" or "failed" or "unknown"); attempt++)
        {
            await Task.Delay(200, _token);
            item = (await browser.GetFromJsonAsync("api/v1/outbox", CowlookJsonContext.Default.OutboxList, _token))!.Items.Single(other => other.Id == item.Id);
        }

        Assert.Equal(("done", null, 0), (item.State, item.Problem, item.Warnings.Count));

        Task<SenderVerdict> CheckAsync(string address) =>
            SendAsync(HttpMethod.Post, "senders/actions/check", new(account, address), CowlookJsonContext.Default.SenderCheck, CowlookJsonContext.Default.SenderVerdict);

        async Task<TAnswer> SendAsync<TRequest, TAnswer>(HttpMethod method, string path, TRequest body, JsonTypeInfo<TRequest> requestType, JsonTypeInfo<TAnswer> answerType)
        {
            using var request = new HttpRequestMessage(method, $"api/v1/{path}") { Content = JsonContent.Create(body, requestType) };
            using var response = await browser.SendAsync(request, _token);
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(_token));
            return (await response.Content.ReadFromJsonAsync(answerType, _token))!;
        }
    }

    private async Task SignInAndLeaveAsync(RigInstallation rig, string name)
    {
        var mailbox = $"{name}@rig.test";
        var others = await rig.ListAppPasswordsAsync(mailbox);
        var (browser, principal) = await SignInAsync(rig, mailbox);
        using var _ = browser;
        Assert.Single((await rig.ListAppPasswordsAsync(mailbox)).Except(others));
        var (credential, details) = await rig.Server.Services.InScopeAsync(new PrincipalScope(principal), async services =>
        {
            var account = Assert.Single(await services.GetRequiredService<IAccountRepository>().ListAsync(new(principal), _token));
            var found = await services.GetRequiredService<IBackEndCredentialProvider>().FindAsync(account.Scope, _token);
            return (found!, await services.GetRequiredService<IBroker>().GetMailboxAsync(found!.GrantId, _token));
        });
        Assert.StartsWith("a1 OK", await LogInAsync(credential));
        Assert.Contains(new(mailbox, "ownAddress"), details.Senders);
        Assert.Equal(name == "alias", details.Senders.Contains(new("office@rig.test", "alias")));

        browser.DefaultRequestHeaders.Add(ApiHeaders.Principal, principal.Value.ToString("D"));

        // The same password opens the filters, over STARTTLS, and mailcow's Pigeonhole can do everything the editor offers.
        var accounts = (await browser.GetFromJsonAsync("api/v1/accounts", CowlookJsonContext.Default.AccountListResponse, _token))!.Items;
        var rules = (await browser.GetFromJsonAsync($"api/v1/accounts/{accounts[0].Id}/rules?refresh=true", CowlookJsonContext.Default.RuleSetDocument, _token))!;
        Assert.False(rules.IsStale);
        Assert.Equal((12, 7, true), (rules.Abilities.Conditions.Count, rules.Abilities.Actions.Count, rules.Abilities.PreviousScript));
        Assert.Equal(HttpStatusCode.OK, (await browser.PostAsync("api/v1/sessions/actions/end-all", null, _token)).StatusCode);
        await rig.Server.Services.GetRequiredService<GrantSynchronizer>().SynchronizeAsync(_token);
        for (var attempt = 0; attempt < 40 && (await rig.ListAppPasswordsAsync(mailbox)).Except(others).Any(); attempt++)
        {
            await Task.Delay(500, _token);
        }

        Assert.Empty((await rig.ListAppPasswordsAsync(mailbox)).Except(others));
    }

    private async Task<(HttpClient Browser, PrincipalId Principal)> SignInAsync(RigInstallation rig, string mailbox)
    {
        var browser = TestUser.OpenAnonymousBrowser(rig.Server);
        using var mailcow = new RigBrowser(RigInstallation.CreateHandler());
        var start = await browser.GetAsync("auth/oauth/mailcow/start", _token);
        browser.DefaultRequestHeaders.Add("Cookie", CookieOf(start, "cowlook-sign-in"));
        var answer = await mailcow.ConfirmAsync(start.Headers.Location!, mailbox);
        Assert.NotNull(answer);
        var back = await browser.GetAsync(answer.PathAndQuery, _token);
        Assert.Equal("/", back.Headers.Location?.OriginalString);
        browser.DefaultRequestHeaders.Remove("Cookie");
        browser.DefaultRequestHeaders.Add("Cookie", CookieOf(back, SessionCookie.InsecureName));
        browser.DefaultRequestHeaders.Add(ApiHeaders.Client, "tests");
        var bootstrap = JsonNode.Parse(await browser.GetStringAsync("api/v1/bootstrap", _token))!;
        Assert.Equal(mailbox, (string)bootstrap["session"]!["principal"]!["name"]!);
        return (browser, new((Guid)bootstrap["session"]!["principal"]!["id"]!));
    }

    private static string CookieOf(HttpResponseMessage response, string name) => Assert.Single(
        response.Headers.GetValues("Set-Cookie"), value => value.StartsWith($"{name}=", StringComparison.Ordinal) && !value.StartsWith($"{name}=;", StringComparison.Ordinal))
        .Split(';')[0];

    private async Task<string> LogInAsync(BackEndCredential credential)
    {
        using var client = new TcpClient();
        await client.ConnectAsync(RigInstallation.Mailcow.Host, 993, _token);
        await using var stream = new SslStream(client.GetStream(), leaveInnerStreamOpen: false);
        await stream.AuthenticateAsClientAsync(RigInstallation.CreateTls(), _token);
        using var reader = new StreamReader(stream, Encoding.ASCII);
        await reader.ReadLineAsync(_token);
        await stream.WriteAsync(Encoding.ASCII.GetBytes($"a1 LOGIN \"{credential.UserName}\" \"{credential.Password}\"\r\n"), _token);
        while (await reader.ReadLineAsync(_token) is { } line)
        {
            if (line.StartsWith("a1 ", StringComparison.Ordinal))
            {
                return line;
            }
        }

        return "";
    }
}
