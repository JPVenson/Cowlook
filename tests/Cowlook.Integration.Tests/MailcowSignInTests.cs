using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Cowlook.Contracts;
using Cowlook.Core.Broker;
using Cowlook.Core.Credentials;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Cowlook.Persistence;
using Cowlook.Persistence.Repositories;
using Cowlook.Server.Http;
using Cowlook.Server.Services;
using Cowlook.Server.Services.Operations;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Cowlook.Integration.Tests;

/// <summary>The way from the start page through mailcow into the mailbox, and every way out (architecture/03).</summary>
public sealed class MailcowSignInTests(CowlookServer server) : IAsyncLifetime
{
    private const string Alice = "alice@example.test";

    private readonly CancellationToken _token = TestContext.Current.CancellationToken;
    private readonly TestClock _clock = new();
    private FakeMailcow _mailcow = null!;
    private WebApplicationFactory<Program> _host = null!;
    private string _database = "";

    public async ValueTask InitializeAsync()
    {
        _mailcow = await FakeMailcow.StartAsync(_clock);
        _mailcow.AddMailbox(Alice);
        _database = await server.CreateDatabaseAsync();
        _host = server.StartAnother(_database, _clock, CowlookServer.ProductionSettings)
            .WithWebHostBuilder(host => host.ConfigureTestServices(services => services.AddSingleton<IBroker>(_mailcow.CreateBrokerClient())));
    }

    public async ValueTask DisposeAsync()
    {
        await _host.DisposeAsync();
        await _mailcow.DisposeAsync();
    }

    [Fact]
    public async Task Somebody_opens_a_page_signs_in_at_mailcow_and_arrives_there()
    {
        using var browser = new Browser(_host);
        var page = await browser.GetAsync("/?folder=sent");
        Assert.Equal("/login?returnPath=%2F%3Ffolder%3Dsent", page.Headers.Location?.OriginalString);
        var login = await browser.GetAsync(page.Headers.Location!.OriginalString);
        var html = await login.Content.ReadAsStringAsync(_token);
        Assert.Contains("""<form action="/auth/oauth/mailcow/start" method="get">""", html, StringComparison.Ordinal);
        Assert.Contains("form-action 'self' https://mailcow.example;", Assert.Single(login.Headers.GetValues("Content-Security-Policy")), StringComparison.Ordinal);
        Assert.DoesNotContain("not completed", html, StringComparison.Ordinal);

        var start = await browser.GetAsync("/auth/oauth/mailcow/start?returnPath=%2F%3Ffolder%3Dsent");
        Assert.Contains("not completed", await (await browser.GetAsync("/login")).Content.ReadAsStringAsync(_token), StringComparison.Ordinal);
        var back = await browser.GetAsync(_mailcow.Confirm(start.Headers.Location!, Alice).PathAndQuery);
        Assert.Equal((HttpStatusCode.SeeOther, "/?folder=sent"), (back.StatusCode, back.Headers.Location?.OriginalString));
        var cookie = Assert.Single(back.Headers.GetValues("Set-Cookie"), value => value.StartsWith("__Host-cowlook=", StringComparison.Ordinal));
        Assert.All(["secure", "httponly", "samesite=lax", "path=/", "expires="], part => Assert.Contains(part, cookie, StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain("domain=", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("not completed", await (await browser.GetAsync("/login")).Content.ReadAsStringAsync(_token), StringComparison.Ordinal);

        var bootstrap = JsonNode.Parse(await (await browser.GetAsync("/api/v1/bootstrap")).Content.ReadAsStringAsync(_token))!;
        Assert.Equal((Alice, "Alice Example"), ((string)bootstrap["session"]!["principal"]!["name"]!, (string)bootstrap["session"]!["principal"]!["displayName"]!));

        // The store has the app password only in encrypted form, and the account can use it.
        var password = (string)Assert.Single(_mailcow.AppPasswords[Alice])["password"]!;
        var stored = Assert.Single(await ReadAsync(database => database.AppPasswords.Unscoped("a test looks at everything").ToListAsync(_token)));
        Assert.DoesNotContain(password, Encoding.UTF8.GetString(stored.ProtectedSecret), StringComparison.Ordinal);
        Assert.Equal(password, (await FindCredentialAsync())?.Password);
        Assert.Equal(["app-password.created", "session.signed-in"], (await AuditAsync()).Select(line => line.Name).Order());
    }

    [Fact]
    public async Task A_second_browser_uses_the_same_app_password_and_both_stay_signed_in()
    {
        using var first = await SignInAsync();
        using var second = await SignInAsync(isSharedComputer: true);
        Assert.Single(_mailcow.AppPasswords[Alice]);
        Assert.Equal(HttpStatusCode.OK, (await first.GetAsync("/api/v1/session")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await second.GetAsync("/api/v1/session")).StatusCode);
        Assert.DoesNotContain("expires", second.LastSessionCookie, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Simultaneous_first_sign_ins_all_work_and_leave_one_app_password()
    {
        var browsers = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => SignInAsync()));
        Assert.Single(_mailcow.AppPasswords[Alice]);
        foreach (var browser in browsers)
        {
            Assert.Equal(HttpStatusCode.OK, (await browser.GetAsync("/api/v1/session")).StatusCode);
            browser.Dispose();
        }

        Assert.Single(await ReadAsync(database => database.Principals.Unscoped("a test looks at everything").ToListAsync(_token)));
    }

    [Fact]
    public async Task An_answer_works_once_in_the_browser_that_asked_and_for_ten_minutes()
    {
        using var browser = new Browser(_host);
        var answer = _mailcow.Confirm((await browser.GetAsync("/auth/oauth/mailcow/start")).Headers.Location!, Alice).PathAndQuery;
        using var stranger = new Browser(_host);
        await RefuseAsync(stranger, answer, SignInReasons.StateInvalid);

        // Without the cookie of the right browser it is not even used up.
        Assert.Equal("/", (await browser.GetAsync(answer)).Headers.Location?.OriginalString);
        await RefuseAsync(browser, answer, SignInReasons.StateInvalid);

        answer = _mailcow.Confirm((await browser.GetAsync("/auth/oauth/mailcow/start")).Headers.Location!, Alice).PathAndQuery;
        _clock.Advance(TimeSpan.FromMinutes(10));
        await RefuseAsync(browser, answer, SignInReasons.StateInvalid);
        await RefuseAsync(browser, "/auth/oauth/mailcow/callback?error=access_denied", SignInReasons.StateInvalid);
        Assert.Equal(HttpStatusCode.NotFound, (await browser.GetAsync("/auth/oauth/other/start")).StatusCode);
    }

    [Theory]
    [InlineData("//evil.example/"), InlineData("https://evil.example/"), InlineData("/\\evil.example"), InlineData("evil"), InlineData("/a\nb")]
    public async Task The_way_back_never_leaves_this_application(string returnPath)
    {
        using var browser = new Browser(_host);
        var start = await browser.GetAsync($"/auth/oauth/mailcow/start?returnPath={Uri.EscapeDataString(returnPath)}");
        var back = await browser.GetAsync(_mailcow.Confirm(start.Headers.Location!, Alice).PathAndQuery);
        Assert.Equal("/", back.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task Every_refusal_ends_on_a_page_that_explains_it_and_creates_nothing()
    {
        await RefuseAsync("", SignInReasons.NoMailbox, "There is no mailbox behind this sign-in");
        _mailcow.Mailboxes[Alice]["attributes"]!["force_pw_update"] = "1";
        await RefuseAsync(Alice, SignInReasons.PasswordChangeRequired, "Change your password in mailcow first");
        _mailcow.AddMailbox(Alice);
        _mailcow.Mailboxes[Alice]["active_int"] = "2";
        await RefuseAsync(Alice, SignInReasons.MailboxInactive, "This mailbox is not available");
        _mailcow.AddMailbox(Alice);
        _mailcow.Failure = 502;
        await RefuseAsync(Alice, SignInReasons.TemporarilyUnavailable, "temporarily unavailable");
        _mailcow.Failure = null;
        Assert.Empty(_mailcow.AppPasswords);
        Assert.Empty(await ReadAsync(database => database.Principals.Unscoped("a test looks at everything").ToListAsync(_token)));

        (await SignInAsync()).Dispose();
        _mailcow.AppPasswords[Alice][0]["active"] = 0;
        await RefuseAsync(Alice, SignInReasons.AccessDisabled, "switched off in mailcow");
        _mailcow.Failure = 401;
        await RefuseAsync(Alice, SignInReasons.TemporarilyUnavailable, "temporarily unavailable");
        Assert.Equal(6, (await AuditAsync()).Count(line => line.Name == "session.sign-in-failed"));

        async Task RefuseAsync(string mailbox, string reason, string text)
        {
            using var browser = new Browser(_host);
            var start = await browser.GetAsync("/auth/oauth/mailcow/start");
            await this.RefuseAsync(browser, _mailcow.Confirm(start.Headers.Location!, mailbox).PathAndQuery, reason);
            Assert.Contains(text, await (await browser.GetAsync($"/signed-out?reason={reason}")).Content.ReadAsStringAsync(_token), StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task A_password_change_at_mailcow_ends_every_session_within_the_hour()
    {
        using var first = await SignInAsync();
        using var second = await SignInAsync();
        await SynchronizeAsync();
        _mailcow.Mailboxes[Alice]["attributes"]!["passwd_update"] = "2026-12-27 12:10:00";
        _clock.Advance(TimeSpan.FromHours(1));
        await SynchronizeAsync();
        foreach (var browser in new[] { first, second })
        {
            var answer = await browser.GetAsync("/api/v1/session");
            Assert.Equal(SignInReasons.CredentialRejected, (await answer.AssertProblemAsync(401, ProblemCodes.Unauthenticated)).Reason);
        }

        Assert.Empty(_mailcow.AppPasswords[Alice]);
        Assert.Null(await FindCredentialAsync());
        using var again = await SignInAsync();
        Assert.Equal(HttpStatusCode.OK, (await again.GetAsync("/api/v1/session")).StatusCode);
        Assert.Single(await ReadAsync(database => database.Principals.Unscoped("a test looks at everything").ToListAsync(_token)));
    }

    [Fact]
    public async Task A_new_mailbox_under_an_old_address_starts_empty()
    {
        using var old = await SignInAsync();
        var before = Assert.Single(await ReadAsync(database => database.Principals.Unscoped("a test looks at everything").ToListAsync(_token)));

        // What the former owner left on the disk: a message they opened, a file they attached, a message on its way.
        var account = Assert.Single(await _host.Services.InScopeAsync(null, services => services.GetRequiredService<IAccountRepository>().ListScopesByBackEndAsync("mailcow", _token)));
        var operation = await AddOperationAsync(account);
        var root = server.DirectoryOf(_database);
        string[] left = [$"data/cache/messages/{account.AccountId.Value:N}/{Guid.NewGuid():N}.eml", $"data/files/{account.AccountId.Value:N}/{Guid.NewGuid():N}", $"data/spool/{operation:N}.eml"];
        foreach (var path in left.Select(path => Path.Combine(root, path)))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await File.WriteAllTextAsync(path, "Private", _token);
        }

        _mailcow.AddMailbox(Alice, created: "2026-12-27 12:00:00");
        using var successor = await SignInAsync();
        var after = Assert.Single(await ReadAsync(database => database.Principals.Unscoped("a test looks at everything").ToListAsync(_token)));
        Assert.NotEqual(before.Id, after.Id);
        Assert.Equal(HttpStatusCode.Unauthorized, (await old.GetAsync("/api/v1/session")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await successor.GetAsync("/api/v1/session")).StatusCode);
        Assert.All(left, path => Assert.False(File.Exists(Path.Combine(root, path)), path));
        Assert.Empty(await ReadAsync(database => database.SendOperations.Unscoped("a test looks at everything").ToListAsync(_token)));
        Assert.Contains(await AuditAsync(), line => (line.Name, line.Reason, line.PrincipalId) == (AuditEvents.PrincipalRemoved, AccountCleaner.MailboxRecreated, before.Id));
    }

    [Fact]
    public async Task A_mailbox_that_is_gone_takes_its_copy_along_but_not_what_its_owner_wrote()
    {
        using var browser = await SignInAsync();
        await SynchronizeAsync();
        var account = Assert.Single(await _host.Services.InScopeAsync(null, services => services.GetRequiredService<IAccountRepository>().ListScopesByBackEndAsync("mailcow", _token)));
        var file = Path.Combine(server.DirectoryOf(_database), "data", "cache", "messages", $"{account.AccountId.Value:N}", $"{Guid.NewGuid():N}.eml");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        await File.WriteAllTextAsync(file, "Private", _token);

        // Nobody can use a mailbox any more that was added to one that is gone.
        var added = new AccountDto(Core.Identifiers.AccountId.New(), account.PrincipalId, "partner", "imap", "me", "me@partner.example", null, IsPrimary: false, _clock.GetUtcNow());
        await _host.Services.InScopeAsync(new Core.Identifiers.PrincipalScope(account.PrincipalId), async services =>
        {
            await using var transaction = await services.GetRequiredService<IUnitOfWork>().BeginAsync(_token);
            services.GetRequiredService<IAccountRepository>().Add(added);
            services.GetRequiredService<IChangeScopeRepository>().Add(added.Scope);
            services.GetRequiredService<IAccountCredentialRepository>().Add(new(added.Scope, "entered-one", [42], _clock.GetUtcNow()));
            await transaction.CommitAsync(_token);
        });
        _mailcow.Mailboxes.Remove(Alice);
        _clock.Advance(TimeSpan.FromHours(1));
        await SynchronizeAsync();

        // The job in the background was told about it and begins at once.
        for (var attempt = 0; attempt < 100 && (await AuditAsync()).Count(line => line.Name == AuditEvents.DataPurged) < 2; attempt++)
        {
            await Task.Delay(100, _token);
        }

        Assert.False(File.Exists(file));
        Assert.Equal([account.AccountId.Value, added.Id.Value], (await AuditAsync()).Where(line => (line.Name, line.Reason) == (AuditEvents.DataPurged, AccountCleaner.MailboxGone)).Select(line => line.AccountId!.Value));
        Assert.Empty(await ReadAsync(database => database.AccountCredentials.Unscoped("a test looks at everything").ToListAsync(_token)));
        Assert.Single(await ReadAsync(database => database.Principals.Unscoped("a test looks at everything").ToListAsync(_token)));
    }

    [Fact]
    public async Task Signing_out_keeps_the_access_for_the_background_and_signing_out_everywhere_gives_it_back()
    {
        using var first = await SignInAsync();
        using var second = await SignInAsync();
        var signOut = await first.PostAsync("/api/v1/session/sign-out");
        Assert.Equal("""{"nextUrl":"/signed-out?reason=signed-out"}""", await signOut.Content.ReadAsStringAsync(_token));
        var page = await (await first.GetAsync("/signed-out?reason=signed-out")).Content.ReadAsStringAsync(_token);
        Assert.Contains("""<form action="https://mailcow.example/" method="post" id="leave-mailcow">""", page, StringComparison.Ordinal);
        await SynchronizeAsync();
        Assert.Single(_mailcow.AppPasswords[Alice]);
        Assert.NotNull(await FindCredentialAsync());

        // A message on its way keeps the access until it has left. Nothing else does.
        var account = (await ReadAsync(database => database.Accounts.Unscoped("a test looks at everything").ToListAsync(_token))).Single();
        var scope = new AccountScope(new(account.PrincipalId), new(account.Id));
        var pending = new SendOperationDto(Guid.CreateVersion7(), scope.AccountId, Guid.CreateVersion7(), SendStates.Scheduled, null, Alice, "Waiting", ["ben@example.org"], "waiting@example.org",
            _clock.GetUtcNow().AddHours(2), _clock.GetUtcNow().AddHours(26), _clock.GetUtcNow().AddHours(2), 0, null, null, null, null, [], _clock.GetUtcNow(), null);
        await ChangeOutboxAsync(outbox =>
        {
            outbox.Add(scope, pending);
            return Task.CompletedTask;
        });
        await second.PostAsync("/api/v1/sessions/actions/end-all");
        await SynchronizeAsync();
        Assert.Single(_mailcow.AppPasswords[Alice]);
        Assert.NotNull(await FindCredentialAsync());

        await ChangeOutboxAsync(outbox => outbox.UpdateAsync(scope, pending with { State = SendStates.Done, FinishedAt = _clock.GetUtcNow() }, [SendStates.Scheduled], _token));
        await SynchronizeAsync();
        Assert.Null(await FindCredentialAsync());
        Assert.Empty(_mailcow.AppPasswords[Alice]);

        Task ChangeOutboxAsync(Func<IOutboxRepository, Task> change) => _host.Services.InScopeAsync(new PrincipalScope(scope.PrincipalId), async services =>
        {
            await using var transaction = await services.GetRequiredService<IUnitOfWork>().BeginAsync(_token);
            await change(services.GetRequiredService<IOutboxRepository>());
            await transaction.CommitAsync(_token);
        });
        Assert.Empty(await ReadAsync(database => database.AppPasswords.Unscoped("a test looks at everything").ToListAsync(_token)));
        Assert.Contains(await AuditAsync(), line => line.Name == "app-password.released");
    }

    [Fact]
    public async Task The_sweeper_ends_sessions_nobody_asks_about()
    {
        using var usual = await SignInAsync();
        using var shared = await SignInAsync(isSharedComputer: true);
        _clock.Advance(TimeSpan.FromHours(1));
        await SweepAsync();
        Assert.Equal([SignInReasons.Idle], await ReasonsAsync());
        _clock.Advance(TimeSpan.FromDays(7));
        await SweepAsync();
        Assert.Equal([SignInReasons.Idle, SignInReasons.Idle], await ReasonsAsync());
        Assert.Equal(2, (await AuditAsync()).Count(line => line is { Name: "session.ended", Reason: SignInReasons.Idle }));
        _clock.Advance(TimeSpan.FromDays(180) + TimeSpan.FromSeconds(1));
        await SweepAsync();
        Assert.Empty(await AuditAsync());

        Task SweepAsync() => _host.Services.GetServices<Microsoft.Extensions.Hosting.IHostedService>().OfType<SessionSweeper>().Single().SweepAsync(_token);
        Task<string[]> ReasonsAsync() => ReadAsync(database => database.Sessions.Unscoped("a test looks at everything")
            .Where(row => row.EndReason != null).Select(row => row.EndReason!).ToArrayAsync(_token));
    }

    [Fact]
    public async Task The_broker_answers_nobody_without_the_token_and_knows_no_address_as_an_argument()
    {
        using var stranger = _mailcow.OpenBroker();
        foreach (var path in new[] { "v1/sign-ins", "v1/grants/sync", "v1/grants/x/check", "v1/grants/x/release" })
        {
            using var body = HttpAssertions.Json("""{"held":[],"code":"x"}""");
            Assert.Equal(HttpStatusCode.Unauthorized, (await stranger.PostAsync(path, body, _token)).StatusCode);
        }

        Assert.Equal("ok", await stranger.GetStringAsync("health", _token));
        using var wrong = _mailcow.CreateBrokerClient("wrong");
        await Assert.ThrowsAsync<BrokerUnavailableException>(() => wrong.SyncAsync([], _token));
        using var client = _mailcow.CreateBrokerClient();
        await Assert.ThrowsAsync<BrokerUnavailableException>(() => client.GetMailboxAsync(Alice, _token));
        Assert.Equal(new(false, GrantEndReasons.Unknown), await client.CheckAsync("unknown", _token));
        await client.ReleaseAsync("unknown", _token);
    }

    private async Task<Browser> SignInAsync(bool isSharedComputer = false)
    {
        var browser = new Browser(_host);
        var start = await browser.GetAsync($"/auth/oauth/mailcow/start{(isSharedComputer ? "?sharedComputer=on" : "")}");
        var back = await browser.GetAsync(_mailcow.Confirm(start.Headers.Location!, Alice).PathAndQuery);
        Assert.Equal("/", back.Headers.Location?.OriginalString);
        var session = JsonNode.Parse(await (await browser.GetAsync("/api/v1/bootstrap")).Content.ReadAsStringAsync(_token))!["session"]!;
        browser.Principal = (string)session["principal"]!["id"]!;
        return browser;
    }

    private async Task<Guid> AddOperationAsync(Core.Identifiers.AccountScope account)
    {
        var now = _clock.GetUtcNow();
        var operation = new SendOperationDto(Guid.CreateVersion7(), account.AccountId, Guid.CreateVersion7(), SendStates.Unknown, null, Alice, "Private", ["ann@example.org"], "a@b", now,
            now, null, 1, now, null, null, null, [], now, null);
        await _host.Services.InScopeAsync(new Core.Identifiers.PrincipalScope(account.PrincipalId), async services =>
        {
            await using var transaction = await services.GetRequiredService<IUnitOfWork>().BeginAsync(_token);
            services.GetRequiredService<IOutboxRepository>().Add(account, operation);
            await transaction.CommitAsync(_token);
        });
        return operation.Id;
    }

    private async Task RefuseAsync(Browser browser, string answer, string reason)
    {
        var refused = await browser.GetAsync(answer);
        Assert.Equal((HttpStatusCode.SeeOther, $"/signed-out?reason={reason}"), (refused.StatusCode, refused.Headers.Location?.OriginalString));
        Assert.False(refused.Headers.TryGetValues("Set-Cookie", out var cookies) && cookies.Any(cookie => cookie.StartsWith("__Host-cowlook=", StringComparison.Ordinal)));
    }

    private async Task SynchronizeAsync()
    {
        // As the two processes do it: the broker works, the server asks, the broker cleans up.
        await _mailcow.Keeper.WorkAsync(_token);
        await _host.Services.GetRequiredService<GrantSynchronizer>().SynchronizeAsync(_token);
        await _mailcow.Keeper.WorkAsync(_token);
    }

    private Task<BackEndCredential?> FindCredentialAsync() => _host.Services.InScopeAsync(null, async services =>
    {
        var account = Assert.Single(await services.GetRequiredService<IAccountRepository>().ListScopesByBackEndAsync("mailcow", _token));
        services.GetRequiredService<Core.Identifiers.DataScope>().Bind(new Core.Identifiers.PrincipalScope(account.PrincipalId));
        return await services.GetRequiredService<IBackEndCredentialProvider>().FindAsync(account, _token);
    });

    private Task<Persistence.Entities.AuditEventEntity[]> AuditAsync() =>
        ReadAsync(database => database.AuditEvents.OrderBy(row => row.Id).ToArrayAsync(_token));

    private Task<T> ReadAsync<T>(Func<CowlookDbContext, Task<T>> read) =>
        _host.Services.InScopeAsync(null, services => read(services.GetRequiredService<CowlookDbContext>()));

    /// <summary>A browser with a cookie jar that follows nothing by itself.</summary>
    private sealed class Browser(WebApplicationFactory<Program> host) : IDisposable
    {
        private readonly CookieContainer _cookies = new();
        private readonly HttpClient _http = host.CreateClient(new() { BaseAddress = new("https://mail.example/"), AllowAutoRedirect = false, HandleCookies = false });

        public string? Principal { get; set; }
        public string LastSessionCookie { get; private set; } = "";

        public Task<HttpResponseMessage> GetAsync(string path) => SendAsync(new(HttpMethod.Get, path));

        public Task<HttpResponseMessage> PostAsync(string path) => SendAsync(new(HttpMethod.Post, path));

        public void Dispose() => _http.Dispose();

        private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request)
        {
            var address = new Uri(_http.BaseAddress!, request.RequestUri!);
            request.Headers.Add("Sec-Fetch-Site", "same-origin");
            if (_cookies.GetCookieHeader(address) is { Length: > 0 } cookies)
            {
                request.Headers.Add("Cookie", cookies);
            }

            if (address.AbsolutePath.StartsWith("/api", StringComparison.Ordinal))
            {
                request.Headers.Add(ApiHeaders.Client, "tests");
                if (Principal is not null)
                {
                    request.Headers.Add(ApiHeaders.Principal, Principal);
                }
            }

            var response = await _http.SendAsync(request, TestContext.Current.CancellationToken);
            foreach (var cookie in response.Headers.TryGetValues("Set-Cookie", out var values) ? values : [])
            {
                _cookies.SetCookies(address, cookie);
                LastSessionCookie = cookie.StartsWith($"{SessionCookie.Name}=", StringComparison.Ordinal) ? cookie : LastSessionCookie;
            }

            return response;
        }
    }
}
