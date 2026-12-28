using System.Net;
using System.Net.Sockets;
using System.Text;
using Cowlook.Core.Calendar;
using Cowlook.Core.Providers;
using Cowlook.Providers.Dav.Protocol;
using Microsoft.AspNetCore.Http;
using Xunit;
using static Cowlook.Providers.Dav.Tests.Protocol.ScriptedServer;

namespace Cowlook.Providers.Dav.Tests.Protocol;

/// <summary>Rules of the transport: credentials, redirects, limits and errors.</summary>
public sealed class DavClientTests : IAsyncLifetime
{
    private const string Principal = "/dav/me@example.org/";
    private const string Home = Principal + "Calendar/";
    private const string Personal = Home + "personal/";

    private ScriptedServer _server = null!;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _server = await StartAsync();

    public ValueTask DisposeAsync() => _server.DisposeAsync();

    [Fact]
    public async Task Requests_carry_the_credential_and_one_fixed_name()
    {
        Answer(context => ReplyMultistatus(context, Resource(Personal, "<d:resourcetype><d:collection/><c:calendar/></d:resourcetype>")));
        Assert.Single(await Open().ListCalendarsAsync(Token));
        Assert.Equal(2, _server.Requests.Count);
        Assert.All(_server.Requests, request =>
        {
            Assert.Equal("Basic " + Convert.ToBase64String("me@example.org:s3cret"u8), request.Authorization);
            Assert.Equal("cowlook-dav/1", request.UserAgent);
        });
        Assert.Equal([(Principal, "0"), (Home, "1")], _server.Requests.Select(request => (request.Path, request.Depth)));
    }

    [Fact]
    public async Task A_refused_credential_is_reported_and_never_sent_again()
    {
        Answer(context => Reply(context, 401));
        var calendars = Open();
        Assert.Equal(ProviderErrorKind.AuthenticationFailed, await FailureOf(() => calendars.ListCalendarsAsync(Token)));
        Assert.Equal(ProviderErrorKind.AuthenticationFailed, await FailureOf(() => calendars.ListCalendarsAsync(Token)));
        Assert.Single(_server.Requests);
        Assert.Single(_server.Credentials.Rejected);

        // A new password is tried.
        _server.Credentials.Current = new("me@example.org", "new");
        await FailureOf(() => calendars.ListCalendarsAsync(Token));
        Assert.Equal(2, _server.Requests.Count);
    }

    [Theory]
    [InlineData(301, true)]
    [InlineData(302, true)]
    [InlineData(307, true)]
    [InlineData(308, true)]
    [InlineData(303, false)]
    public async Task Reading_follows_a_redirect_on_the_same_server(int status, bool isFollowed)
    {
        Answer(context => context.Request.Path.Value!.StartsWith("/dav/", StringComparison.Ordinal)
            ? Reply(context, status, "", ("Location", "/moved" + context.Request.Path))
            : ReplyMultistatus(context, Resource(Personal, "<d:resourcetype><c:calendar/></d:resourcetype>")));
        if (isFollowed)
        {
            Assert.Single(await Open().ListCalendarsAsync(Token));
            Assert.All(_server.Requests, request => Assert.Equal("PROPFIND", request.Method));
        }
        else
        {
            Assert.Equal(ProviderErrorKind.ProtocolViolation, await FailureOf(() => Open().ListCalendarsAsync(Token)));
        }
    }

    [Theory]
    [InlineData("https://evil.example/dav/")]
    [InlineData("//evil.example/dav/")]
    [InlineData("http://localhost:1/dav/")]
    [InlineData("http://user:pass@127.0.0.1/dav/")]
    [InlineData("file:///etc/passwd")]
    [InlineData("")]
    public async Task No_redirect_leads_to_another_host(string location)
    {
        await using var other = await StartAsync();
        Answer(context => Reply(context, 307, "", ("Location", location.Replace("localhost:1", other.BaseUrl.Authority, StringComparison.Ordinal))));
        var failure = await FailureOf(() => Open().ListCalendarsAsync(Token));
        Assert.True(failure is ProviderErrorKind.Rejected or ProviderErrorKind.ProtocolViolation, failure.ToString());
        Assert.Empty(other.Requests);
    }

    [Fact]
    public async Task Redirects_in_a_circle_end()
    {
        Answer(context => Reply(context, 302, "", ("Location", context.Request.Path.Value!)));
        Assert.Equal(ProviderErrorKind.ProtocolViolation, await FailureOf(() => Open().ListCalendarsAsync(Token)));
        Assert.Equal(4, _server.Requests.Count);
    }

    [Theory]
    [InlineData("<!DOCTYPE d [<!ENTITY a \"b\">]><d:multistatus xmlns:d=\"DAV:\">&a;</d:multistatus>")]
    [InlineData("<!DOCTYPE d SYSTEM \"http://evil.example/x.dtd\"><d:multistatus xmlns:d=\"DAV:\"/>")]
    [InlineData("<d:multistatus xmlns:d=\"DAV:\">&undefined;</d:multistatus>")]
    [InlineData("<d:multistatus xmlns:d=\"DAV:\"><d:response>")]
    [InlineData("<html><body>Sign in</body></html>")]
    [InlineData("not xml")]
    [InlineData("")]
    public async Task Bad_xml_is_a_violation_of_the_protocol(string body)
    {
        Answer(context => Reply(context, 207, body));
        Assert.Equal(ProviderErrorKind.ProtocolViolation, await FailureOf(() => Open().ListCalendarsAsync(Token)));
    }

    [Fact]
    public async Task Deep_nesting_is_refused()
    {
        Answer(context => Reply(context, 207, "<d:multistatus xmlns:d=\"DAV:\">" + string.Concat(Enumerable.Repeat("<a>", 100_000))));
        Assert.Equal(ProviderErrorKind.ProtocolViolation, await FailureOf(() => Open().ListCalendarsAsync(Token)));
    }

    [Fact]
    public async Task An_answer_that_is_too_large_is_cut_off()
    {
        Answer(async context =>
        {
            context.Response.StatusCode = 207;
            var block = new byte[64 * 1024];
            for (var index = 0; index < 1_000 && !context.RequestAborted.IsCancellationRequested; index++)
            {
                await context.Response.Body.WriteAsync(block);
            }
        });
        Assert.Equal(ProviderErrorKind.LimitExceeded,
            await FailureOf(() => Open(options => options with { MaxResponseBytes = 100_000 }).ListCalendarsAsync(Token)));
    }

    [Fact]
    public async Task A_slow_server_is_given_up()
    {
        Answer(context => Task.Delay(TimeSpan.FromSeconds(30), context.RequestAborted));
        Assert.Equal(ProviderErrorKind.Timeout,
            await FailureOf(() => Open(options => options with { Timeout = TimeSpan.FromMilliseconds(200) }).ListCalendarsAsync(Token)));
    }

    [Fact]
    public async Task An_abandoned_request_keeps_its_place_until_the_answer()
    {
        var release = new TaskCompletionSource();
        Answer(async context =>
        {
            await release.Task;
            await ReplyMultistatus(context);
        });
        var calendars = Open(options => options with { MaxConcurrentRequests = 1 });
        using var impatient = new CancellationTokenSource();
        var abandoned = calendars.ListCalendarsAsync(impatient.Token);
        await WaitForAsync(() => _server.Requests.Count == 1);
        await impatient.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => abandoned);

        var second = calendars.ListCalendarsAsync(Token);
        await Task.Delay(100, Token);
        Assert.Single(_server.Requests);
        release.SetResult();
        Assert.Empty(await second);
        Assert.Equal(3, _server.Requests.Count);
    }

    [Fact]
    public async Task Never_more_requests_at_once_than_allowed()
    {
        int running = 0, highest = 0;
        Answer(async context =>
        {
            InterlockedMax(ref highest, Interlocked.Increment(ref running));
            await Task.Delay(20);
            Interlocked.Decrement(ref running);
            await ReplyMultistatus(context);
        });
        var calendars = Open(options => options with { MaxConcurrentRequests = 3 });
        await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => calendars.ListCalendarsAsync(Token)));
        Assert.Equal(3, highest);
    }

    [Theory]
    [InlineData(403, "", ProviderErrorKind.PermissionDenied)]
    [InlineData(403, "<d:error xmlns:d=\"DAV:\"><c:max-resource-size xmlns:c=\"urn:ietf:params:xml:ns:caldav\"/></d:error>", ProviderErrorKind.LimitExceeded)]
    [InlineData(409, "<d:error xmlns:d=\"DAV:\"><c:no-uid-conflict xmlns:c=\"urn:ietf:params:xml:ns:caldav\"/></d:error>", ProviderErrorKind.AlreadyExists)]
    [InlineData(404, "", ProviderErrorKind.NotFound)]
    [InlineData(405, "", ProviderErrorKind.NotSupported)]
    [InlineData(413, "", ProviderErrorKind.LimitExceeded)]
    [InlineData(429, "", ProviderErrorKind.Throttled)]
    [InlineData(500, "", ProviderErrorKind.Transient)]
    [InlineData(502, "", ProviderErrorKind.Transient)]
    [InlineData(503, "", ProviderErrorKind.Throttled)]
    [InlineData(507, "", ProviderErrorKind.QuotaExceeded)]
    [InlineData(200, "<x/>", ProviderErrorKind.ProtocolViolation)]
    public async Task Answers_are_mapped_to_the_shared_kinds(int status, string body, ProviderErrorKind expected)
    {
        Answer(context => Reply(context, status, body, ("Retry-After", "17")));
        var failure = await Assert.ThrowsAsync<ProviderException>(() => Open().ListCalendarsAsync(Token));
        Assert.Equal((expected, TimeSpan.FromSeconds(17)), (failure.Kind, status < 300 ? TimeSpan.FromSeconds(17) : failure.RetryAfter));
        Assert.DoesNotContain("s3cret", failure.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_server_that_is_gone_is_unreachable()
    {
        var calendars = Open(options => options with { BaseUrl = new("http://127.0.0.1:1/dav/") });
        Assert.Equal(ProviderErrorKind.Unreachable, await FailureOf(() => calendars.ListCalendarsAsync(Token)));
        Assert.Equal(ProviderErrorKind.TlsFailure, await FailureOf(() =>
            Open(options => options with { BaseUrl = new($"https://127.0.0.1:{_server.BaseUrl.Port}/dav/") }).ListCalendarsAsync(Token)));
    }

    [Fact]
    public async Task A_server_that_closes_every_connection_loses_no_request()
    {
        // HTTP/1.0, as Radicale speaks it.
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var connections = 0;
        var server = Task.Run(async () =>
        {
            while (true)
            {
                using var socket = await listener.AcceptTcpClientAsync();
                connections++;
                var stream = socket.GetStream();
                var request = new StringBuilder();
                var buffer = new byte[4096];
                while (!request.ToString().EndsWith("</propfind>", StringComparison.Ordinal))
                {
                    request.Append(Encoding.UTF8.GetString(buffer, 0, await stream.ReadAsync(buffer)));
                }

                const string Body = "<multistatus xmlns=\"DAV:\"/>";
                await stream.WriteAsync(Encoding.UTF8.GetBytes($"HTTP/1.0 207 Multi-Status\r\nContent-Length: {Body.Length}\r\n\r\n{Body}"));
            }
        }, Token);
        var calendars = Open(options => options with { BaseUrl = new($"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/dav/") });
        for (var index = 0; index < 100; index++)
        {
            Assert.Empty(await calendars.ListCalendarsAsync(Token));
        }

        Assert.Equal(101, connections);
        listener.Stop();
        await Assert.ThrowsAnyAsync<Exception>(() => server);
    }

    [Theory]
    [InlineData("http://mail.example.org/SOGo/dav/")]
    [InlineData("ftp://mail.example.org/")]
    [InlineData("https://user:pass@mail.example.org/")]
    [InlineData("https://mail.example.org/?a=b")]
    [InlineData("/relative")]
    public void An_address_without_tls_or_with_extras_is_refused(string address) =>
        Assert.Throws<ArgumentException>(() => new DavOptions { BaseUrl = new(address, UriKind.RelativeOrAbsolute) }.Validate());

    [Theory]
    [InlineData("/dav/a@b/c%40d.ics", "/dav/a@b/c@d.ics")]
    [InlineData("/dav/%7Euser/B%C3%BCro%20x/", "/dav/~user/B%C3%BCro%20x/")]
    [InlineData("/dav/Büro x/", "/dav/B%C3%BCro%20x/")]
    [InlineData("/dav/a%2Fb.ics", "/dav/a%2Fb.ics")]
    [InlineData("https://mail.example.org/dav/x.ics?a=b#c", "/dav/x.ics")]
    [InlineData("https://MAIL.example.org:443/dav/x.ics", "/dav/x.ics")]
    [InlineData("https://evil.example/dav/x.ics", null)]
    [InlineData("http://mail.example.org/dav/x.ics", null)]
    [InlineData("//evil.example/dav/x.ics", null)]
    [InlineData("/dav/../admin/", null)]
    [InlineData("/dav/%2E%2E/admin/", null)]
    [InlineData("/dav/a%0Ab", null)]
    [InlineData("dav/x", null)]
    [InlineData("", null)]
    public void Addresses_have_one_spelling(string href, string? expected) =>
        Assert.Equal(expected, DavPath.Normalize(href, new("https://mail.example.org/dav/")));

    private ICalendarProvider Open(Func<DavOptions, DavOptions>? change = null) => _server.Open(DavDialect.Sogo, change).Calendars;

    private void Answer(Func<HttpContext, Task> handler) => _server.Handler = (context, _) => handler(context);

    private static async Task<ProviderErrorKind> FailureOf(Func<Task> action) => (await Assert.ThrowsAsync<ProviderException>(action)).Kind;

    private static async Task WaitForAsync(Func<bool> condition)
    {
        while (!condition())
        {
            await Task.Delay(10, Token);
        }
    }

    private static void InterlockedMax(ref int target, int value)
    {
        for (var current = target; value > current; current = target)
        {
            if (Interlocked.CompareExchange(ref target, value, current) == current)
            {
                return;
            }
        }
    }
}
