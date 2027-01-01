using System.Net;
using System.Net.Http.Json;
using Cowlook.Contracts;
using Cowlook.Core.Repositories;
using Cowlook.Persistence;
using Cowlook.Persistence.Repositories;
using Cowlook.Server.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Cowlook.Integration.Tests;

/// <summary>Where somebody is signed in, and how one of these sessions ends from another one.</summary>
public sealed class SessionListTests(CowlookServer server)
{
    private const string UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64; rv:140.0) Gecko/20100101 Firefox/140.0";
    private const string Address = "192.0.2.77";

    private readonly CancellationToken _token = TestContext.Current.CancellationToken;

    [Fact]
    public async Task People_see_their_browsers_in_plain_words_and_nothing_that_identifies_a_device()
    {
        var user = await TestUser.SignInAsync(server);
        using var browser = user.OpenBrowser(server);
        var (_, other) = await SignInElsewhereAsync(user, isSharedComputer: true);

        var text = await browser.GetStringAsync("api/v1/sessions", _token);
        Assert.DoesNotContain(Address, text, StringComparison.Ordinal);
        Assert.DoesNotContain("Mozilla", text, StringComparison.Ordinal);
        var entries = await ListAsync(browser);
        Assert.Equal(2, entries.Count);

        // This one was opened without a header, as the rows from before this list are.
        Assert.Equal((true, false, null, null), (entries[0].IsCurrent, entries[0].IsSharedComputer, entries[0].Browser, entries[0].System));
        Assert.Equal((other, false, true, BrowserCodes.Firefox, SystemCodes.Windows),
            (entries[1].Id, entries[1].IsCurrent, entries[1].IsSharedComputer, entries[1].Browser, entries[1].System));

        var stored = await server.Services.InScopeAsync(user.Scope, services => services.GetRequiredService<CowlookDbContext>().Sessions
            .SingleAsync(row => row.Id == other, _token));
        Assert.Null(stored.UserAgent);

        // The id names a session and opens none.
        using var thief = (user with { Secret = $"{other}" }).OpenBrowser(server);
        using var refused = await thief.GetAsync("api/v1/session", _token);
        await refused.AssertProblemAsync(401, ProblemCodes.Unauthenticated);
    }

    [Fact]
    public async Task A_session_that_is_ended_from_elsewhere_stops_at_once_and_takes_nothing_else_along()
    {
        var user = await TestUser.SignInAsync(server);
        using var browser = user.OpenBrowser(server);
        var (elsewhere, id) = await SignInElsewhereAsync(user);
        using var otherBrowser = elsewhere.OpenBrowser(server);
        using var stream = new StreamReader(await otherBrowser.GetStreamAsync("api/v1/stream", _token));
        Assert.Equal("event: state", await stream.ReadLineAsync(_token));

        using var ended = await browser.DeleteAsync($"api/v1/sessions/{id}", _token);
        Assert.Equal(HttpStatusCode.NoContent, ended.StatusCode);
        var rest = await stream.ReadToEndAsync(_token).WaitAsync(TimeSpan.FromSeconds(20), _token);
        Assert.EndsWith("event: session\ndata: {\"status\":\"ended\",\"reason\":\"signed-out\"}\n\n", rest, StringComparison.Ordinal);
        using var after = await otherBrowser.GetAsync("api/v1/session", _token);
        Assert.Equal(SignInReasons.SignedOut, (await after.AssertProblemAsync(401, ProblemCodes.Unauthenticated)).Reason);

        Assert.True(Assert.Single(await ListAsync(browser)).IsCurrent);
        using var again = await browser.DeleteAsync($"api/v1/sessions/{id}", _token);
        await again.AssertProblemAsync(404, ProblemCodes.NotFound);

        await server.Services.InScopeAsync(user.Scope, async services =>
        {
            Assert.False((await services.GetRequiredService<IAppPasswordRepository>().FindAsync(user.Account, _token))!.IsWithdrawn);
            var line = await services.GetRequiredService<CowlookDbContext>().AuditEvents.Unscoped("a test looks at the log")
                .SingleAsync(line => line.SessionId == id && line.Name == AuditEvents.SessionEnded, _token);
            Assert.Equal((SignInReasons.SignedOut, user.Scope.PrincipalId.Value), (line.Reason, line.PrincipalId));
        });
    }

    [Fact]
    public async Task A_session_of_somebody_else_is_like_none()
    {
        var (owner, stranger) = (await TestUser.SignInAsync(server), await TestUser.SignInAsync(server));
        using var ownerBrowser = owner.OpenBrowser(server);
        using var strangerBrowser = stranger.OpenBrowser(server);
        var id = Assert.Single(await ListAsync(ownerBrowser)).Id;
        Assert.DoesNotContain(await ListAsync(strangerBrowser), entry => entry.Id == id);

        using var foreign = await strangerBrowser.DeleteAsync($"api/v1/sessions/{id}", _token);
        using var missing = await strangerBrowser.DeleteAsync($"api/v1/sessions/{Guid.CreateVersion7()}", _token);
        var (first, second) = (await foreign.AssertProblemAsync(404, ProblemCodes.NotFound), await missing.AssertProblemAsync(404, ProblemCodes.NotFound));
        Assert.Equal((second.Title, second.Detail), (first.Title, first.Detail));
        Assert.Single(await ListAsync(ownerBrowser));
    }

    private async Task<(TestUser User, Guid Id)> SignInElsewhereAsync(TestUser user, bool isSharedComputer = false)
    {
        var created = await server.Services.InScopeAsync(user.Scope, services => services.GetRequiredService<ISessionService>()
            .CreateAsync(user.Scope, new("test", isSharedComputer, new(Address, UserAgent)), _token));
        return (user with { Secret = created.Secret }, created.Session.Id.Value);
    }

    private async Task<IReadOnlyList<SessionEntry>> ListAsync(HttpClient browser) =>
        (await browser.GetFromJsonAsync("api/v1/sessions", CowlookJsonContext.Default.SessionList, _token))!.Items;
}
