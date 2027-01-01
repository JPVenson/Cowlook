using System.Net;
using System.Net.Http.Json;
using Cowlook.Contracts;
using Cowlook.Core.Broker;
using Cowlook.Server.Http;
using Cowlook.Server.Services;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using MimeKit;
using Xunit;

namespace Cowlook.Integration.Tests;

/// <summary>One cowlook under several names. Mailcow knows the first one only, and everybody stays at the one they have opened.</summary>
public sealed class SeveralAddressesTests(CowlookServer server)
{
    private const string Main = "https://mail.example", Other = "https://post.example", Alice = "alice@example.test";
    private static readonly CowlookJsonContext Contract = CowlookJsonContext.Default;
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Somebody_signs_in_at_the_second_name_and_stays_there()
    {
        await using var mailcow = await FakeMailcow.StartAsync(TimeProvider.System);
        mailcow.AddMailbox(Alice);
        await using var host = server.StartAnother(await server.CreateDatabaseAsync(), null, [.. CowlookServer.ProductionSettings, ("Cowlook:Hosting:AdditionalUrls:0", Other), ("Cowlook:Hosting:AdditionalUrls:1", "https://third.example:8443/")])
            .WithWebHostBuilder(builder => builder.ConfigureTestServices(services => services.AddSingleton<IBroker>(mailcow.CreateBrokerClient())));
        using var browser = host.CreateClient(new() { AllowAutoRedirect = false, HandleCookies = true });
        browser.DefaultRequestHeaders.Add(ApiHeaders.Client, "tests");

        // Browsers check every redirect after a form, and the last one leads from one name to the other.
        using var login = await browser.GetAsync($"{Other}/login", _token);
        Assert.Contains("form-action 'self' https://mailcow.example https://mail.example https://post.example https://third.example:8443;", Assert.Single(login.Headers.GetValues("Content-Security-Policy")), StringComparison.Ordinal);

        using var start = await browser.GetAsync($"{Other}/auth/oauth/mailcow/start?returnPath=%2F%3Ffolder%3Dsent", _token);
        var answer = mailcow.Confirm(start.Headers.Location!, Alice);
        Assert.Equal(Main, answer.GetLeftPart(UriPartial.Authority));
        using var relayed = await browser.GetAsync(answer, _token);
        Assert.Equal((HttpStatusCode.SeeOther, Other), (relayed.StatusCode, relayed.Headers.Location!.GetLeftPart(UriPartial.Authority)));
        Assert.False(relayed.Headers.Contains("Set-Cookie"));
        using var back = await browser.GetAsync(relayed.Headers.Location, _token);
        Assert.Equal((HttpStatusCode.SeeOther, "/?folder=sent"), (back.StatusCode, back.Headers.Location?.OriginalString));

        // The session is good for the name it was made at.
        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.Unauthorized), (await AskAsync(Other, Other), await AskAsync(Main, Main)));
        Assert.Equal((HttpStatusCode.Forbidden, HttpStatusCode.Forbidden), (await AskAsync(Other, Main), await AskAsync(Other, "https://evil.example")));
        Assert.Equal(HttpStatusCode.BadRequest, await AskAsync("https://evil.example", "https://evil.example"));

        // Signing in at the first one goes as ever.
        using var direct = await browser.GetAsync($"{Main}/auth/oauth/mailcow/start", _token);
        Assert.DoesNotContain('.', System.Web.HttpUtility.ParseQueryString(direct.Headers.Location!.Query)["state"]!);
        using var arrived = await browser.GetAsync(mailcow.Confirm(direct.Headers.Location!, Alice), _token);
        Assert.Equal("/", arrived.Headers.Location?.OriginalString);
        Assert.Equal(HttpStatusCode.OK, await AskAsync(Main, Main));

        async Task<HttpStatusCode> AskAsync(string address, string origin)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"{address}/api/v1/bootstrap");
            request.Headers.Add("Origin", origin);
            using var response = await browser.SendAsync(request, _token);
            return response.StatusCode;
        }
    }

    [Fact]
    public async Task An_answer_is_sent_on_to_a_configured_name_only_and_once()
    {
        await using var host = server.StartAnother(await server.CreateDatabaseAsync(), null, [.. CowlookServer.ProductionSettings, ("Cowlook:Hosting:AdditionalUrls:0", Other)]);
        using var browser = host.CreateClient(new() { AllowAutoRedirect = false });
        var hosting = host.Services.GetRequiredService<Cowlook.Core.Configuration.HostingOptions>();
        var state = ReturnRelay.Mark(new('a', 43), new(Other), hosting);
        Assert.Equal($"{Other}/auth/oauth/mailcow/callback?code=c&state={state}&relayed=1", await FollowAsync($"{Main}/auth/oauth/mailcow/callback?code=c&state={state}"));
        Assert.Equal($"{Other}/auth/link/outlook/callback?error=access_denied&state={state}&relayed=1", await FollowAsync($"{Main}/auth/link/outlook/callback?error=access_denied&state={state}"));

        // A proxy that hides the name must not send a browser round in a circle.
        Assert.Equal("/signed-out?reason=state-invalid", await FollowAsync($"{Main}/auth/oauth/mailcow/callback?code=c&state={state}&relayed=1"));
        Assert.Equal("/signed-out?reason=state-invalid", await FollowAsync($"{Main}/auth/oauth/mailcow/callback?code=c&state={new string('a', 43)}.evil.example"));
        Assert.Equal("/signed-out?reason=state-invalid", await FollowAsync($"{Main}/auth/oauth/mailcow/callback?code=c&state={new string('a', 43)}.AAAAAAAAAAAA"));

        async Task<string?> FollowAsync(string address)
        {
            using var response = await browser.GetAsync(address, _token);
            Assert.Equal(HttpStatusCode.SeeOther, response.StatusCode);
            return response.Headers.Location?.OriginalString;
        }
    }

    [Fact]
    public async Task Links_in_a_message_lead_back_to_the_name_it_is_read_at()
    {
        await using var host = server.StartAnother(await server.CreateDatabaseAsync(), null, ("Cowlook:Hosting:AdditionalUrls:0", "http://post.example:5000/"));
        var letter = MailServer.Letter("Links");
        letter.Body = new TextPart("html") { Text = "<a href=\"mailto:ben@example.org\">Ben</a> <a href=\"http://post.example:5000/mail\">here</a>" };
        var user = await TestUser.SignInAsync(host, letter);
        using var browser = user.OpenBrowser(host);
        foreach (var address in new[] { "http://post.example:5000", "http://localhost:5000" })
        {
            var inbox = (await browser.GetFromJsonAsync($"{address}/api/v1/folders", Contract.FolderListResponse, _token))!.Items.Single(folder => folder.Role == "inbox");
            using var listed = await browser.PostAsJsonAsync($"{address}/api/v1/messages/query", new MessageQuery(new([inbox.Id])), Contract.MessageQuery, _token);
            var message = (await listed.Content.ReadFromJsonAsync(Contract.MessageWindow, _token))!.Items[0].Message;
            var body = (await browser.GetFromJsonAsync($"{address}/api/v1/messages/{message.Id}/body", Contract.MessageBody, _token))!;
            Assert.Contains($"{address}/mail/compose/new?link=", body.Html, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("mail.example", Main)]
    [InlineData("MAIL.example:443", Main)]
    [InlineData("post.example", Other)]
    [InlineData("third.example:8443", "https://third.example:8443")]
    [InlineData("third.example", "https://third.example:8443")]
    [InlineData("evil.example", Main)]
    [InlineData("post.example.evil.example", Main)]
    public void A_request_only_chooses_among_the_configured_names(string host, string expected) => Assert.Equal(new Uri(expected),
        PublicAddressMiddleware.Find(new(new(Main), [], 1) { AdditionalUrls = [new(Other), new("https://third.example:8443")] }, new(host)));
}
