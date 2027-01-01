using System.Text.Json;
using Cowlook.Contracts;
using Cowlook.Core.Repositories;
using Cowlook.Core.Sessions;
using Cowlook.Core.Settings;
using Cowlook.Persistence;
using Cowlook.Server.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Cowlook.Integration.Tests;

public sealed class ServiceTests(CowlookServer server)
{
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;

    private static SignInIdentity IdentityFor(string name) => new("mailcow", "imap", name, $"{name}@example.test", DisplayName: null, AccountDisplayName: null);

    [Fact]
    public async Task Simultaneous_first_sign_ins_of_one_person_end_up_with_one_principal()
    {
        var identity = IdentityFor(Guid.NewGuid().ToString("N"));
        var scopes = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => server.Services.InScopeAsync(null,
            services => services.GetRequiredService<IPrincipalService>().FindOrCreateAsync(identity, _token))));
        var principal = Assert.Single(scopes.Distinct());
        await server.Services.InScopeAsync(principal, async services =>
            Assert.Single(await services.GetRequiredService<IAccountRepository>().ListAsync(principal, _token)));
    }

    [Fact]
    public async Task Only_one_of_many_writers_can_consume_a_version_of_the_settings()
    {
        var user = await TestUser.SignInAsync(server);
        var etag = (await SettingsAsync(user, service => service.GetAsync(user.Scope, _token))).Etag;
        var updates = await Task.WhenAll(Enumerable.Range(0, 8).Select(index => SettingsAsync(user, service => service.UpdateAsync(
            user.Scope, Patch(index % 2 == 0 ? """{"appearance":{"theme":"dark"}}""" : """{"appearance":{"theme":"light"}}"""), [etag], _token))));

        var winner = Assert.Single(updates, update => update.IsAccepted);
        Assert.All(updates, update => Assert.Equal(winner.Current.Etag, update.Current.Etag));
        Assert.Equivalent(winner.Current.Values, (await SettingsAsync(user, service => service.GetAsync(user.Scope, _token))).Values, strict: true);
    }

    [Fact]
    public async Task Writers_without_a_condition_never_lose_each_others_choices()
    {
        var user = await TestUser.SignInAsync(server);
        string[] patches =
        [
            """{"appearance":{"theme":"dark"}}""", """{"general":{"language":"de"}}""",
            """{"mail":{"list":{"density":"compact"}}}""", """{"mail":{"list":{"previewLines":2}}}""",
            """{"mail":{"list":{"senderFirst":false}}}""", """{"mail":{"readingPane":{"position":"right"}}}"""
        ];
        await Task.WhenAll(patches.Select(patch =>
            SettingsAsync(user, service => service.UpdateAsync(user.Scope, Patch(patch), null, _token))));
        Assert.Equal(patches.Length, (await SettingsAsync(user, service => service.GetAsync(user.Scope, _token))).ExplicitKeys.Count);
    }

    [Fact]
    public async Task Favourites_of_each_kind_are_stored_by_themselves()
    {
        var user = await TestUser.SignInAsync(server);
        Assert.Empty((await SettingsAsync(user, service => service.GetAsync(user.Scope, _token))).Values.Mail.Folders.Categories!);

        var folder = Guid.CreateVersion7();
        await SettingsAsync(user, service => service.UpdateAsync(user.Scope, Patch($$$$"""{"mail":{"folders":{"favourites":["{{{{folder}}}}"]}}}"""), null, _token));
        await SettingsAsync(user, service => service.UpdateAsync(user.Scope, Patch("""{"mail":{"folders":{"categories":["work","$label1"]}}}"""), null, _token));
        var folders = (await SettingsAsync(user, service => service.GetAsync(user.Scope, _token))).Values.Mail.Folders;
        Assert.Equal(folder, Assert.Single(folders.Favourites));
        Assert.Equal(["work", "$label1"], folders.Categories!);
    }

    [Fact]
    public async Task An_update_that_changes_nothing_keeps_the_etag()
    {
        var user = await TestUser.SignInAsync(server);
        var dark = Patch("""{"appearance":{"theme":"dark"}}""");
        var first = await SettingsAsync(user, service => service.UpdateAsync(user.Scope, dark, null, _token));
        var second = await SettingsAsync(user, service => service.UpdateAsync(user.Scope, dark, ["*"], _token));
        Assert.True(second.IsAccepted);
        Assert.Equal(first.Current.Etag, second.Current.Etag);
    }

    [Fact]
    public async Task Sessions_end_when_idle_and_activity_never_extends_the_absolute_limit()
    {
        var clock = new TestClock();
        await using var host = server.StartAnother(await server.CreateDatabaseAsync(), clock,
            ("Cowlook:Session:IdleTimeout", "02:00:00"), ("Cowlook:Session:AbsoluteTimeout", "05:00:00"));
        var scope = await host.Services.InScopeAsync(null, services => services.GetRequiredService<IPrincipalService>()
            .FindOrCreateAsync(IdentityFor("timed"), _token));
        var (active, idle, shared) = (await CreateAsync(false), await CreateAsync(false), await CreateAsync(true));

        clock.Advance(TimeSpan.FromMinutes(59));
        Assert.NotNull((await ValidateAsync(active)).Session);
        clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(new(null, SignInReasons.Idle), await ValidateAsync(shared));
        Assert.Equal(new(null, SignInReasons.Idle), await ValidateAsync(shared));
        clock.Advance(TimeSpan.FromHours(1));
        Assert.Equal(new(null, SignInReasons.Idle), await ValidateAsync(idle));
        Assert.NotNull((await ValidateAsync(active)).Session);
        clock.Advance(TimeSpan.FromMinutes(119));
        Assert.NotNull((await ValidateAsync(active)).Session);
        clock.Advance(TimeSpan.FromMinutes(61));
        Assert.Equal(new(null, SignInReasons.Absolute), await ValidateAsync(active));
        Assert.Equal(new(null, SignInReasons.None), await ValidateAsync("made up"));

        // Ended rows stay for the audit retention, each with its reason.
        var reasons = await host.Services.InScopeAsync(scope, services => services.GetRequiredService<CowlookDbContext>().Sessions
            .Where(row => row.EndedAt != null).OrderBy(row => row.EndedAt).Select(row => row.EndReason!).ToArrayAsync(_token));
        Assert.Equal([SignInReasons.Idle, SignInReasons.Idle, SignInReasons.Absolute], reasons);

        async Task<string> CreateAsync(bool isSharedComputer) => (await host.Services.InScopeAsync(scope, services =>
            services.GetRequiredService<ISessionService>().CreateAsync(scope, new("test", isSharedComputer), _token))).Secret;

        Task<SessionValidation> ValidateAsync(string secret) => host.Services.InScopeAsync(null, services =>
            services.GetRequiredService<ISessionService>().ValidateAsync(secret, _token));
    }

    [Fact]
    public async Task The_oldest_session_makes_room_for_the_twenty_first()
    {
        // With a clock of its own, because "oldest" must not depend on the clock of the machine.
        var clock = new TestClock();
        await using var host = server.StartAnother(await server.CreateDatabaseAsync(), clock);
        var user = await TestUser.SignInAsync(host);
        for (var count = 0; count < SessionPolicy.MaxSessionsPerPrincipal; count++)
        {
            clock.Advance(TimeSpan.FromSeconds(1));
            await user.SignInAgainAsync(host);
        }

        var active = await host.Services.InScopeAsync(user.Scope, services =>
            services.GetRequiredService<ISessionRepository>().ListActiveAsync(user.Scope, _token));
        Assert.Equal(SessionPolicy.MaxSessionsPerPrincipal, active.Count);
        Assert.Equal(new(null, SignInReasons.SessionLimit), await host.Services.InScopeAsync(null, services =>
            services.GetRequiredService<ISessionService>().ValidateAsync(user.Secret, _token)));
    }

    [Fact]
    public async Task The_store_keeps_only_the_hash_of_a_session_secret()
    {
        var user = await TestUser.SignInAsync(server);
        var hash = await server.Services.InScopeAsync(user.Scope,
            services => services.GetRequiredService<CowlookDbContext>().Sessions.Select(row => row.SecretHash).SingleAsync(_token));
        Assert.NotEqual(Convert.FromHexString(user.Secret), hash);
        Assert.Equal(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(user.Secret)), hash);
    }

    private Task<TResult> SettingsAsync<TResult>(TestUser user, Func<ISettingsService, Task<TResult>> work) =>
        server.Services.InScopeAsync(user.Scope, services => work(services.GetRequiredService<ISettingsService>()));

    private static SettingsPatch Patch(string json)
    {
        using var document = JsonDocument.Parse(json);
        return new(document.RootElement);
    }
}
