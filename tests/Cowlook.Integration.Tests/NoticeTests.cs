using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Cowlook.Contracts;
using Cowlook.Server.Services.Notices;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MimeKit;
using Xunit;
using static Cowlook.Integration.Tests.GroupwareClient;

namespace Cowlook.Integration.Tests;

/// <summary>Notices while no tab is open: cowlook speaks to a push service, which hands them to the browser.</summary>
public sealed class NoticeTests(CowlookServer server) : IAsyncDisposable
{
    private static readonly CowlookJsonContext Contract = CowlookJsonContext.Default;
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;
    private readonly ConcurrentQueue<(string Path, string Authorization, string Ttl, byte[] Content)> _sent = new();
    private WebServer? _service;
    private WebApplicationFactory<Program>? _host;
    private HttpStatusCode _answer = HttpStatusCode.Created;

    [Fact]
    public async Task New_mail_reaches_a_browser_without_a_tab_and_only_there()
    {
        var host = await StartAsync();
        var user = await TestUser.SignInAsync(host);
        using var browser = user.OpenBrowser(host);
        using var device = new TestBrowser();
        var before = await GetAsync(browser);
        Assert.Equal((NoticeTargetStates.Off, 87), (before.State, before.Key!.Length));
        Assert.Equal(NoticeTargetStates.On, (await SetAsync(browser, device.Request())).State);
        Assert.Equal(NoticeTargetStates.On, (await GetAsync(browser)).State);

        await user.DeliverAsync(host, "INBOX", Letter("Nora Berg", "The new timetable"));
        var notice = device.Read((await NextAsync(device)).Content);
        Assert.Equal(("mail", "Nora Berg", "The new timetable", 1), (notice.Kind, notice.Title, notice.Body, notice.Unread));
        Assert.Equal($"/mail?open={notice.Id}", notice.Url);

        // What was already read somewhere else, and what a rule has put away, is no news.
        await user.DeliverAsync(host, "Archive", Letter("Nora Berg", "Filed away"));
        await user.DeliverAsync(host, "INBOX", Letter("Nora Berg", "One"), Letter("Nora Berg", "Two"), Letter("Nora Berg", "Three"), Letter("Nora Berg", "Four"));
        Assert.Equal("4 new messages", device.Read((await NextAsync(device)).Content).Title);
        Assert.DoesNotContain(_sent, sent => sent.Path == device.Path);
    }

    [Fact]
    public async Task Whoever_does_not_want_details_gets_none()
    {
        var host = await StartAsync();
        var user = await TestUser.SignInAsync(host);
        using var browser = user.OpenBrowser(host);
        using var device = new TestBrowser();
        await SetAsync(browser, device.Request(showsDetails: false, language: "de"));
        await user.DeliverAsync(host, "INBOX", Letter("Nora Berg", "Diagnosis"));
        var notice = device.Read((await NextAsync(device)).Content);
        Assert.Equal(("Neue Nachricht", ""), (notice.Title, notice.Body));

        // Somebody who wants no notices of mail at all gets none here either.
        using (var changed = await browser.PatchAsJsonAsync("api/v1/settings", new ViewSettingsPatch(General: new(MailNotices: false)), Contract.ViewSettingsPatch, _token))
        {
            Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
        }

        await user.DeliverAsync(host, "INBOX", Letter("Nora Berg", "More"));
        using var example = await browser.PostAsync("api/v1/session/notices/actions/test", null, _token);
        Assert.True((await example.Content.ReadFromJsonAsync(Contract.NoticeTestResponse, _token))!.IsTaken);
        Assert.Equal("Es funktioniert", device.Read((await NextAsync(device)).Content).Title);
    }

    [Fact]
    public async Task The_request_proves_who_sends_it()
    {
        var host = await StartAsync();
        var user = await TestUser.SignInAsync(host);
        using var browser = user.OpenBrowser(host);
        using var device = new TestBrowser();
        var key = (await SetAsync(browser, device.Request())).Key;
        using (await browser.PostAsync("api/v1/session/notices/actions/test", null, _token))
        {
        }

        var (_, authorization, ttl, _) = await NextAsync(device);
        Assert.Equal("60", ttl);
        Assert.EndsWith($", k={key}", authorization, StringComparison.Ordinal);
        var claims = JsonDocument.Parse(System.Buffers.Text.Base64Url.DecodeFromChars(authorization.Split('.')[1])).RootElement;
        Assert.Equal("https://fcm.googleapis.com", claims.GetProperty("aud").GetString());
        Assert.InRange(claims.GetProperty("exp").GetInt64(), DateTimeOffset.UtcNow.ToUnixTimeSeconds(), DateTimeOffset.UtcNow.AddHours(24).ToUnixTimeSeconds());
    }

    [Fact]
    public async Task A_reminder_comes_once_when_it_is_due()
    {
        var host = await StartAsync();
        using var client = await OpenAsync(host);
        using var device = new TestBrowser();
        await SetAsync(client.Browser, device.Request());
        var start = DateTimeOffset.UtcNow.AddMinutes(10);
        await client.CreateEventAsync(new(new("utc", Utc: Whole(start)), new("utc", Utc: Whole(start.AddHours(1))), "Inspection", "Pier 4", Reminders: [new(MinutesBefore: 10)]));

        // As after a restart: it looks back a little, because the one that runs by itself has been here before the event was.
        using var worker = ActivatorUtilities.CreateInstance<NoticeWorker>(host.Services);
        await worker.RunAsync(_token);
        var notice = device.Read((await NextAsync(device)).Content);
        Assert.Equal(("reminder", "Inspection", "/calendar"), (notice.Kind, notice.Title, notice.Url));
        Assert.EndsWith(" · Pier 4", notice.Body, StringComparison.Ordinal);
        await worker.RunAsync(_token);
        Assert.DoesNotContain(_sent, sent => sent.Path == device.Path);

        static DateTimeOffset Whole(DateTimeOffset time) => new(time.Year, time.Month, time.Day, time.Hour, time.Minute, 0, TimeSpan.Zero);
    }

    [Fact]
    public async Task A_browser_that_has_gone_or_signed_out_hears_nothing_more()
    {
        var host = await StartAsync();
        var user = await TestUser.SignInAsync(host);
        using var browser = user.OpenBrowser(host);
        using var device = new TestBrowser();
        await SetAsync(browser, device.Request());
        _answer = HttpStatusCode.Gone;
        using (var example = await browser.PostAsync("api/v1/session/notices/actions/test", null, _token))
        {
            Assert.False((await example.Content.ReadFromJsonAsync(Contract.NoticeTestResponse, _token))!.IsTaken);
        }

        Assert.Equal(NoticeTargetStates.Off, (await GetAsync(browser)).State);
        await NextAsync(device);

        _answer = HttpStatusCode.Created;
        await SetAsync(browser, device.Request());
        using (await browser.PostAsync("api/v1/session/sign-out", null, _token))
        {
        }

        await user.DeliverAsync(host, "INBOX", Letter("Nora Berg", "Too late"));
        await Task.Delay(400, _token);
        Assert.Empty(_sent);
    }

    [Fact]
    public async Task Only_a_browser_of_ones_own_can_be_named()
    {
        var host = await StartAsync();
        var user = await TestUser.SignInAsync(host);
        using var browser = user.OpenBrowser(host);
        using var device = new TestBrowser();
        foreach (var wrong in new[]
        {
            device.Request() with { Endpoint = "https://intranet.example.org/hook" }, device.Request() with { Key = "AAAA" }, device.Request() with { Secret = "AAAA" },
            device.Request() with { Zone = "Nowhere/Land" }, device.Request() with { Language = "xx" }
        })
        {
            using var refused = await browser.PutAsJsonAsync("api/v1/session/notices", wrong, Contract.NoticeTargetRequest, _token);
            await refused.AssertProblemAsync(400, ProblemCodes.ValidationFailed);
        }

        Assert.Equal(NoticeTargetStates.Off, (await GetAsync(browser)).State);
    }

    public async ValueTask DisposeAsync()
    {
        if (_host is not null)
        {
            await _host.DisposeAsync();
        }

        if (_service is not null)
        {
            await _service.DisposeAsync();
        }
    }

    private async Task<WebApplicationFactory<Program>> StartAsync()
    {
        _service = await WebServer.StartAsync(async context =>
        {
            using var content = new MemoryStream();
            await context.Request.Body.CopyToAsync(content);
            _sent.Enqueue((context.Request.Path, context.Request.Headers.Authorization.ToString(), context.Request.Headers["TTL"].ToString(), content.ToArray()));
            context.Response.StatusCode = (int)_answer;
        });
        return _host = server.StartAnother(await server.CreateDatabaseAsync()).WithWebHostBuilder(host => host.ConfigureTestServices(services =>
            services.Replace(ServiceDescriptor.Singleton(provider => new PushClient(provider.GetRequiredService<PushKey>(), [], _service.Address)))));
    }

    private async Task<(string Path, string Authorization, string Ttl, byte[] Content)> NextAsync(TestBrowser device)
    {
        for (var attempt = 0; attempt < 100; attempt++)
        {
            if (_sent.TryDequeue(out var sent))
            {
                Assert.Equal(device.Path, sent.Path);
                return sent;
            }

            await Task.Delay(100, _token);
        }

        throw new InvalidOperationException("No notice has come.");
    }

    private Task<NoticeTargetResponse> GetAsync(HttpClient browser) => browser.GetFromJsonAsync("api/v1/session/notices", Contract.NoticeTargetResponse, _token)!;

    private async Task<NoticeTargetResponse> SetAsync(HttpClient browser, NoticeTargetRequest request)
    {
        using var response = await browser.PutAsJsonAsync("api/v1/session/notices", request, Contract.NoticeTargetRequest, _token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync(Contract.NoticeTargetResponse, _token))!;
    }

    private static MimeMessage Letter(string name, string subject) =>
        new([new MailboxAddress(name, "nora@example.org")], [new MailboxAddress(null, "me@example.test")], subject, new TextPart("plain") { Text = "Hello" });
}
