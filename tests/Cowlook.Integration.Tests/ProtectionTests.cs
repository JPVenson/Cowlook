using System.Net.Http.Json;
using Cowlook.Contracts;
using Cowlook.Persistence;
using Cowlook.Server.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Cowlook.Integration.Tests;

/// <summary>The spam filter of one mailbox (architecture/02, section 5.7), from the browser to what mailcow is sent.</summary>
public sealed class ProtectionTests(CowlookServer server)
{
    private const string Alice = "alice@example.test";
    private static readonly CowlookJsonContext Contract = CowlookJsonContext.Default;
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;
    private readonly TestClock _clock = new();

    [Fact]
    public async Task The_broker_changes_only_what_belongs_to_the_mailbox_of_the_grant()
    {
        await using var mailcow = await FakeMailcow.StartAsync(_clock, offersSpamFilter: true);
        using var broker = mailcow.CreateBrokerClient();
        var grant = await SignInAsync(mailcow, Alice);
        mailcow.Policies[1001] = ("example.test", "wl", "*@partner.example");
        mailcow.Policies[1002] = ("ben@example.test", "bl", "ann@example.org");
        Assert.True(await broker.ChangeProtectionAsync(grant, new(JunkStrictness.Strict, "daily", "all", EncryptedArrival: true, Sender: new("ann@example.org", true)), _token));
        var found = (await broker.FindProtectionAsync(grant, _token))!;
        Assert.Equal((JunkStrictness.Strict, 4.8, 15, "daily", "all", true, false), (found.Strictness, found.JunkScore, found.RefuseScore, found.HeldBackMail, found.HeldBackKinds, found.EncryptedArrival, found.EncryptedSending));
        Assert.Equal([new("ann@example.org", true), new("*@partner.example", true, IsForDomain: true)], found.Senders);
        Assert.Equal("4.8,15", mailcow.SpamScores[Alice]);

        Assert.True(await broker.ChangeProtectionAsync(grant, new(JunkStrictness.Usual, Sender: new("ann@example.org", null)), _token));
        Assert.Empty(mailcow.SpamScores);
        Assert.Equal([1001, 1002], mailcow.Policies.Keys.Order());
        Assert.False(await broker.ChangeProtectionAsync(grant, new(Sender: new("no address", true)), _token));
        Assert.False(await broker.ChangeProtectionAsync("nobody", new(JunkStrictness.Strict), _token));
        Assert.Null(await broker.FindProtectionAsync("nobody", _token));
    }

    [Fact]
    public async Task Rooms_are_told_without_a_switch_to_whoever_has_signed_in()
    {
        await using var mailcow = await FakeMailcow.StartAsync(_clock);
        using var broker = mailcow.CreateBrokerClient();
        Assert.Equal([new("room1@example.test", "Room 1", "room")], await broker.ListRoomsAsync(await SignInAsync(mailcow, Alice), _token));
        Assert.Empty(await broker.ListRoomsAsync("nobody", _token));
    }

    [Fact]
    public async Task Without_the_consent_of_the_operator_nothing_is_said_or_changed()
    {
        await using var mailcow = await FakeMailcow.StartAsync(_clock);
        using var broker = mailcow.CreateBrokerClient();
        var grant = await SignInAsync(mailcow, Alice);
        Assert.Null(await broker.FindProtectionAsync(grant, _token));
        Assert.False(await broker.ChangeProtectionAsync(grant, new(JunkStrictness.Strict), _token));
        Assert.Empty(mailcow.SpamScores);
    }

    [Fact]
    public async Task A_person_changes_one_thing_after_the_other_and_the_log_knows()
    {
        var user = await TestUser.SignInAsync(server);
        using var browser = user.OpenBrowser(server);
        var route = $"api/v1/accounts/{user.Account.AccountId.Value}/protection";
        Assert.Equal(JunkStrictness.Usual, (await browser.GetFromJsonAsync(route, Contract.MailProtection, _token))!.Strictness);
        await ChangeAsync(new(JunkStrictness.Lenient));
        var found = await ChangeAsync(new(Sender: new("example.org", false)));
        Assert.Equal(JunkStrictness.Lenient, found.Strictness);
        Assert.Contains(new("*@example.org", IsTrusted: false), found.Senders);
        foreach (var wrong in new MailProtectionPatch[] { new(JunkStrictness.Own), new(HeldBackMail: "always"), new(Sender: new("x", true)), new(Sender: new("no domain", true)) })
        {
            using var refused = await browser.PatchAsJsonAsync(route, wrong, Contract.MailProtectionPatch, _token);
            await refused.AssertProblemAsync(400, ProblemCodes.ValidationFailed);
        }

        var principal = user.Scope.PrincipalId.Value;
        Assert.Equal(["filter lenient", "refuses example.org"], await server.Services.InScopeAsync(null, services => services.GetRequiredService<CowlookDbContext>().AuditEvents
            .Where(entry => entry.PrincipalId == principal && entry.Name == AuditEvents.ProtectionChanged).OrderBy(entry => entry.Id).Select(entry => entry.Detail!).ToArrayAsync(_token)));

        async Task<MailProtection> ChangeAsync(MailProtectionPatch patch)
        {
            using var response = await browser.PatchAsJsonAsync(route, patch, Contract.MailProtectionPatch, _token);
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(_token));
            return (await response.Content.ReadFromJsonAsync(Contract.MailProtection, _token))!;
        }
    }

    private async Task<string> SignInAsync(FakeMailcow mailcow, string mailbox)
    {
        mailcow.AddMailbox(mailbox);
        return (await mailcow.Keeper.SignInAsync(mailbox, null, new HashSet<string>(), _token)).GrantId;
    }
}
