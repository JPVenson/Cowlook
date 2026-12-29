using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Cowlook.Contracts;
using Cowlook.Core.Broker;
using Cowlook.Persistence;
using Cowlook.Server.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Cowlook.Integration.Tests;

/// <summary>What the spam filter has held back (architecture/02, section 5.5). mailcow knows no owner for its key, so the broker has to.</summary>
public sealed class QuarantineTests(CowlookServer server)
{
    private const string Alice = "alice@example.test";
    private const string Ben = "ben@example.test";
    private static readonly CowlookJsonContext Contract = CowlookJsonContext.Default;
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;
    private readonly TestClock _clock = new();

    [Fact]
    public async Task The_broker_shows_everybody_only_what_was_for_them()
    {
        await using var mailcow = await FakeMailcow.StartAsync(_clock, showsQuarantine: true);
        using var broker = mailcow.CreateBrokerClient();
        var (alice, ben) = (await SignInAsync(mailcow, Alice), await SignInAsync(mailcow, Ben));
        Assert.Empty(await broker.ListQuarantineAsync(alice, _token));

        _clock.Advance(TimeSpan.FromMinutes(1));
        mailcow.HoldBack(7, Alice, "Older", 1_700_000_000);
        mailcow.HoldBack(8, "Alice@Example.test", "Newer", 1_700_000_100, action: "add header");
        mailcow.HoldBack(9, Ben, "For Ben", 1_700_000_200);
        var items = await broker.ListQuarantineAsync(alice, _token);
        Assert.Equal([(8, "Newer", false), (7, "Older", true)], items.Select(item => (item.Id, item.Subject, item.IsRejected)));
        Assert.Equal((DateTimeOffset.FromUnixTimeSeconds(1_700_000_000), 17.5, "sender@elsewhere.example", false), (items[1].HeldAt, items[1].Score, items[1].Sender, items[1].HasVirus));
        Assert.Equal([9], (await broker.ListQuarantineAsync(ben, _token)).Select(item => item.Id));

        // Whoever guesses the number of a message of somebody else learns nothing and changes nothing.
        Assert.Null(await broker.ReadQuarantinedAsync(ben, 7, _token));
        Assert.False(await broker.ReleaseQuarantinedAsync(ben, 7, _token));
        Assert.False(await broker.DeleteQuarantinedAsync(ben, 7, _token));
        Assert.False(await broker.DeleteQuarantinedAsync("nobody", 7, _token));
        Assert.Equal([7, 8, 9], mailcow.Quarantine.Keys.Order());
        Assert.Contains("Subject: Older", System.Text.Encoding.UTF8.GetString((await broker.ReadQuarantinedAsync(alice, 7, _token))!.Message!), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Released_and_deleted_messages_leave_the_list_at_once_and_a_virus_stays()
    {
        await using var mailcow = await FakeMailcow.StartAsync(_clock, showsQuarantine: true);
        using var broker = mailcow.CreateBrokerClient();
        var alice = await SignInAsync(mailcow, Alice);
        mailcow.HoldBack(1, Alice, "Wanted", 1_700_000_000);
        mailcow.HoldBack(2, Alice, "Unwanted", 1_700_000_001);
        mailcow.HoldBack(3, Alice, "Virus", 1_700_000_002, hasVirus: true);
        Assert.Equal([3, 2, 1], await ListAsync());
        Assert.True(await broker.ReleaseQuarantinedAsync(alice, 1, _token));
        Assert.Equal([3, 2], await ListAsync());
        Assert.True(await broker.DeleteQuarantinedAsync(alice, 2, _token));
        Assert.Equal([3], await ListAsync());
        Assert.False(await broker.ReleaseQuarantinedAsync(alice, 3, _token));
        Assert.Equal([1], mailcow.Released);
        Assert.True(await broker.DeleteQuarantinedAsync(alice, 3, _token));
        Assert.Empty(await ListAsync());

        // mailcow answers 200 also if it did nothing.
        mailcow.HoldBack(4, Alice, "Stuck", 1_700_000_003);
        _clock.Advance(TimeSpan.FromMinutes(1));
        mailcow.RefusesRelease = true;
        await Assert.ThrowsAsync<BrokerUnavailableException>(() => broker.ReleaseQuarantinedAsync(alice, 4, _token));
        Assert.Equal([4], await ListAsync());

        async Task<IEnumerable<int>> ListAsync() => (await broker.ListQuarantineAsync(alice, _token)).Select(item => item.Id);
    }

    [Fact]
    public async Task Without_the_consent_of_the_operator_the_broker_never_asks_for_it()
    {
        await using var mailcow = await FakeMailcow.StartAsync(_clock);
        using var broker = mailcow.CreateBrokerClient();
        var alice = await SignInAsync(mailcow, Alice);
        mailcow.HoldBack(1, Alice, "Held", 1_700_000_000);
        Assert.Empty(await broker.ListQuarantineAsync(alice, _token));
        Assert.Null(await broker.ReadQuarantinedAsync(alice, 1, _token));
        Assert.False(await broker.ReleaseQuarantinedAsync(alice, 1, _token));
        Assert.False(await broker.DeleteQuarantinedAsync(alice, 1, _token));
        Assert.Equal(0, mailcow.QuarantineRequests);
    }

    [Fact]
    public async Task A_person_reads_it_as_text_has_it_delivered_or_deletes_it()
    {
        var user = await TestUser.SignInAsync(server);
        using var browser = user.OpenBrowser(server);
        var route = $"api/v1/accounts/{user.Account.AccountId.Value}/quarantine";
        var items = await ListAsync();
        Assert.Equal([("rejected", true), ("virus", false), ("junk", true)], items.Select(item => (item.Reason, item.CanRelease)));

        var preview = (await browser.GetFromJsonAsync($"{route}/{items[0].Id}/preview", Contract.QuarantinePreview, _token))!;
        Assert.Equal(("security@bank.example", "Your account needs attention", "invoice.zip"), (preview.From!.Address, preview.Subject, Assert.Single(preview.Files)));
        Assert.Contains("please confirm your data", preview.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("tracker.example", preview.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("<img", preview.Html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("evil.test/login", preview.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("href", preview.Html, StringComparison.OrdinalIgnoreCase);

        await AssertChangedAsync(HttpMethod.Post, $"{route}/{items[0].Id}/actions/release", HttpStatusCode.NoContent);
        await AssertChangedAsync(HttpMethod.Post, $"{route}/{items[0].Id}/actions/release", HttpStatusCode.NotFound);
        await AssertChangedAsync(HttpMethod.Post, $"{route}/{items[1].Id}/actions/release", HttpStatusCode.NotFound);
        await AssertChangedAsync(HttpMethod.Delete, $"{route}/{items[1].Id}", HttpStatusCode.NoContent);
        await AssertChangedAsync(HttpMethod.Delete, $"{route}/{items[1].Id}", HttpStatusCode.NoContent);
        Assert.Equal([items[2].Id], (await ListAsync()).Select(item => item.Id));

        // Who let something in can be found out later.
        var principal = user.Scope.PrincipalId.Value;
        Assert.Equal([(AuditEvents.QuarantineReleased, $"{items[0].Id}"), (AuditEvents.QuarantineDeleted, $"{items[1].Id}")],
            await server.Services.InScopeAsync(null, async services => (await services.GetRequiredService<CowlookDbContext>().AuditEvents
                .Where(entry => entry.PrincipalId == principal && entry.Name.StartsWith("quarantine.")).OrderBy(entry => entry.Id).ToArrayAsync(_token)).Select(entry => (entry.Name, entry.Detail!)).ToArray()));

        async Task<IReadOnlyList<QuarantineItem>> ListAsync() => (await browser.GetFromJsonAsync(route, Contract.QuarantineList, _token))!.Items;

        async Task AssertChangedAsync(HttpMethod method, string address, HttpStatusCode expected)
        {
            using var response = await browser.SendAsync(new(method, address), _token);
            Assert.Equal(expected, response.StatusCode);
        }
    }

    private async Task<string> SignInAsync(FakeMailcow mailcow, string mailbox)
    {
        mailcow.AddMailbox(mailbox);
        return (await mailcow.Keeper.SignInAsync(mailbox, null, new HashSet<string>(), _token)).GrantId;
    }
}
