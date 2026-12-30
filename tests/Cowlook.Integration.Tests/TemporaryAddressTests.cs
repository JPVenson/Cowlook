using System.Net;
using System.Net.Http.Json;
using Cowlook.Contracts;
using Cowlook.Persistence;
using Cowlook.Server.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Cowlook.Integration.Tests;

/// <summary>Addresses mailcow makes up (architecture/02, section 5.6). An administrator's key may change those of everybody, so the broker has to look.</summary>
public sealed class TemporaryAddressTests(CowlookServer server)
{
    private const string Alice = "alice@example.test";
    private const string Ben = "ben@example.test";
    private static readonly CowlookJsonContext Contract = CowlookJsonContext.Default;
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;
    private readonly TestClock _clock = new();

    [Fact]
    public async Task The_broker_makes_changes_and_deletes_addresses_of_the_own_mailbox_only()
    {
        await using var mailcow = await FakeMailcow.StartAsync(_clock, offersTemporaryAddresses: true);
        using var broker = mailcow.CreateBrokerClient();
        var (alice, ben) = (await SignInAsync(mailcow, Alice), await SignInAsync(mailcow, Ben));
        Assert.Empty(await broker.ListTemporaryAddressesAsync(alice, _token));
        var address = Assert.Single((await broker.AddTemporaryAddressAsync(alice, new(30, "Shop"), _token))!);
        Assert.Equal(("Shop", "@example.test"), (address.Description, address.Address[address.Address.IndexOf('@', StringComparison.Ordinal)..]));
        Assert.Equal(30 * 24, mailcow.TemporaryAddresses[address.Address].Hours);
        Assert.NotNull(address.EndsAt);

        // Whoever guesses the address of somebody else changes nothing.
        Assert.False(await broker.ChangeTemporaryAddressAsync(ben, address.Address, new(1), _token));
        Assert.False(await broker.DeleteTemporaryAddressAsync(ben, address.Address, _token));
        Assert.False(await broker.DeleteTemporaryAddressAsync("nobody", address.Address, _token));
        Assert.Equal(30 * 24, mailcow.TemporaryAddresses[address.Address].Hours);

        Assert.True(await broker.ChangeTemporaryAddressAsync(alice, address.Address, new(null), _token));
        Assert.Null(Assert.Single(await broker.ListTemporaryAddressesAsync(alice, _token)).EndsAt);
        Assert.True(await broker.DeleteTemporaryAddressAsync(alice, address.Address, _token));
        Assert.Empty(mailcow.TemporaryAddresses);
    }

    [Fact]
    public async Task There_is_an_end_to_how_many_somebody_can_have()
    {
        await using var mailcow = await FakeMailcow.StartAsync(_clock, offersTemporaryAddresses: true);
        using var broker = mailcow.CreateBrokerClient();
        var alice = await SignInAsync(mailcow, Alice);
        foreach (var number in Enumerable.Range(1, 100))
        {
            mailcow.TemporaryAddresses[$"{number}@example.test"] = new(Alice, "", 24, false);
        }

        Assert.Null(await broker.AddTemporaryAddressAsync(alice, new(1), _token));
        Assert.Equal(100, mailcow.TemporaryAddresses.Count);
    }

    [Fact]
    public async Task Without_the_consent_of_the_operator_the_broker_makes_none()
    {
        await using var mailcow = await FakeMailcow.StartAsync(_clock);
        using var broker = mailcow.CreateBrokerClient();
        var alice = await SignInAsync(mailcow, Alice);
        Assert.Null(await broker.AddTemporaryAddressAsync(alice, new(1), _token));
        Assert.Empty(await broker.ListTemporaryAddressesAsync(alice, _token));
        Assert.Empty(mailcow.TemporaryAddresses);
    }

    [Fact]
    public async Task A_person_has_addresses_made_and_the_log_says_whose_they_were()
    {
        var user = await TestUser.SignInAsync(server);
        using var browser = user.OpenBrowser(server);
        var route = $"api/v1/accounts/{user.Account.AccountId.Value}/temporary-addresses";
        var made = Assert.Single(await SendAsync(HttpMethod.Post, route, new(7, " Forum ")));
        Assert.Equal("Forum", made.Description);
        Assert.InRange(made.EndsAt!.Value, DateTimeOffset.UtcNow.AddDays(6.9), DateTimeOffset.UtcNow.AddDays(7.1));
        Assert.Null(Assert.Single(await SendAsync(HttpMethod.Put, $"{route}/{Uri.EscapeDataString(made.Address)}", new(null))).EndsAt);
        using (var unknown = await browser.PutAsJsonAsync($"{route}/nobody%40example.test", new(1), Contract.TemporaryAddressRequest, _token))
        {
            await unknown.AssertProblemAsync(404, ProblemCodes.NotFound);
        }

        using (var wrong = await browser.PostAsJsonAsync(route, new(0), Contract.TemporaryAddressRequest, _token))
        {
            Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        }

        Assert.Empty(await SendAsync(HttpMethod.Delete, $"{route}/{Uri.EscapeDataString(made.Address)}", null));
        var principal = user.Scope.PrincipalId.Value;
        Assert.Equal([(AuditEvents.TemporaryAddressAdded, made.Address), (AuditEvents.TemporaryAddressDeleted, made.Address)],
            await server.Services.InScopeAsync(null, async services => (await services.GetRequiredService<CowlookDbContext>().AuditEvents
                .Where(entry => entry.PrincipalId == principal && entry.Name.StartsWith("temporary-address.")).OrderBy(entry => entry.Id).ToArrayAsync(_token)).Select(entry => (entry.Name, entry.Detail!)).ToArray()));

        async Task<IReadOnlyList<TemporaryMailAddress>> SendAsync(HttpMethod method, string address, TemporaryAddressRequest? request)
        {
            using var message = new HttpRequestMessage(method, address) { Content = request is null ? null : JsonContent.Create(request, Contract.TemporaryAddressRequest) };
            using var response = await browser.SendAsync(message, _token);
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(_token));
            return (await response.Content.ReadFromJsonAsync(Contract.TemporaryAddressList, _token))!.Items;
        }
    }

    private async Task<string> SignInAsync(FakeMailcow mailcow, string mailbox)
    {
        mailcow.AddMailbox(mailbox);
        return (await mailcow.Keeper.SignInAsync(mailbox, null, new HashSet<string>(), _token)).GrantId;
    }
}
