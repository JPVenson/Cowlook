using Cowlook.Contracts;
using Cowlook.Providers.Mailcow.Api;
using Cowlook.Providers.Mailcow.Broker;
using Xunit;

namespace Cowlook.Tests;

public sealed class FetchDeskTests
{
    private const string Alice = "alice@example.test";
    private readonly FakeMailcowApi _api = new();
    private readonly FetchDesk _desk;
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;

    public FetchDeskTests()
    {
        _desk = new(_api);
        _api.Sources.AddRange(
        [
            new(1, "Provider", "imap", "all", [], [], TakesPassword: true), new(2, "Branch", null, "domain", ["example.test"], [], TakesPassword: true),
            new(3, "Other branch", null, "domain", ["other.test"], [], TakesPassword: true), new(4, "Hers", null, "user", [], [Alice], TakesPassword: true),
            new(5, "His", null, "user", [], ["ben@example.test"], TakesPassword: true), new(6, "Agree first", null, "all", [], [], TakesPassword: false)
        ]);
    }

    [Fact]
    public async Task People_choose_among_the_servers_that_are_for_them()
    {
        Assert.Equal(["Branch", "Hers", "Provider"], (await _desk.ListAsync(Alice, _token)).Sources.Select(source => source.Name));
        Assert.Equal(["Other branch", "Provider"], (await _desk.ListAsync("zoe@other.test", _token)).Sources.Select(source => source.Name));
        foreach (var foreign in new[] { 3, 5, 6, 99 })
        {
            Assert.False(await _desk.AddAsync(Alice, new(foreign, "old@example.org", "secret"), _token));
        }

        Assert.Empty(_api.SyncJobs);
    }

    [Fact]
    public async Task The_same_mail_is_fetched_once_and_five_mailboxes_at_most()
    {
        Assert.True(await _desk.AddAsync(Alice, new(1, " old@example.org ", "secret", 20, 90, "Old mail"), _token));
        Assert.False(await _desk.AddAsync(Alice, new(1, "OLD@example.org", "secret"), _token));
        Assert.Equal(new MailFetch(101, "Source", "old@example.org", "waiting", 20, 90, "Old mail", IsActive: true), Assert.Single((await _desk.ListAsync(Alice, _token)).Items));
        foreach (var number in Enumerable.Range(1, 4))
        {
            Assert.True(await _desk.AddAsync(Alice, new(1, $"{number}@example.org", "secret"), _token));
        }

        Assert.False(await _desk.AddAsync(Alice, new(1, "6@example.org", "secret"), _token));
        Assert.True(await _desk.AddAsync("ben@example.test", new(1, "old@example.org", "secret"), _token));
    }

    [Fact]
    public async Task What_somebody_else_fetches_is_neither_seen_nor_changed()
    {
        _api.SyncJobs.Add(Job("ben@example.test", hasRun: false, hasSucceeded: false, null));
        Assert.Empty((await _desk.ListAsync(Alice, _token)).Items);
        Assert.False(await _desk.ChangeAsync(Alice, 7, new(IsActive: false), _token));
        Assert.False(await _desk.DeleteAsync(Alice, 7, _token));
        Assert.True(Assert.Single(_api.SyncJobs).IsActive);
        Assert.True(await _desk.ChangeAsync("ben@example.test", 7, new(IsActive: false), _token));
        Assert.False(Assert.Single(_api.SyncJobs).IsActive);
        Assert.True(await _desk.DeleteAsync("ben@example.test", 7, _token));
        Assert.Empty(_api.SyncJobs);
    }

    [Theory]
    [InlineData(false, false, null, "waiting")]
    [InlineData(true, true, "EX_OK", "done")]
    [InlineData(true, false, "EXIT_AUTHENTICATION_FAILURE_USER1", "credentials")]
    [InlineData(true, false, "EXIT_CONNECTION_FAILURE_HOST1", "unreachable")]
    [InlineData(true, false, "EXIT_TLS_FAILURE", "unreachable")]
    [InlineData(true, false, "EXIT_OVERQUOTA", "full")]
    [InlineData(true, false, "EXIT_WITH_ERRORS", "failed")]
    [InlineData(true, false, null, "failed")]
    public async Task What_became_of_it_is_said_in_a_word(bool hasRun, bool hasSucceeded, string? status, string expected)
    {
        _api.SyncJobs.Add(Job(Alice, hasRun, hasSucceeded, status));
        Assert.Equal(expected, Assert.Single((await _desk.ListAsync(Alice, _token)).Items).State);
        _api.SyncJobs[0] = _api.SyncJobs[0] with { IsRunning = true };
        Assert.Equal("running", Assert.Single((await _desk.ListAsync(Alice, _token)).Items).State);
    }

    private static MailcowSyncJob Job(string mailbox, bool hasRun, bool hasSucceeded, string? status) =>
        new(7, mailbox, 1, "Provider", "old@example.org", IsActive: true, IsRunning: false, hasRun, hasSucceeded, status, 60, 0, "");
}
