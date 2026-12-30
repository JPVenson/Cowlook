using Cowlook.Contracts;
using Cowlook.Core.Identifiers;
using Cowlook.Server.Services.Groupware;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Cowlook.Integration.Tests;

/// <summary>A mailbox of Outlook.com that somebody has added to their own.</summary>
internal sealed class OutlookAccount(CowlookServer server, GroupwareClient client, string address)
{
    private static readonly CowlookJsonContext Contract = CowlookJsonContext.Default;

    public AccountScope Scope { get; private set; }

    /// <summary>Agrees at the stand-in for Microsoft, and comes back.</summary>
    public static async Task<OutlookAccount> LinkAsync(CowlookServer server, GroupwareClient client, string address)
    {
        using var response = await client.SendAsync("POST", "accounts/actions/authorize", new("outlook"), Contract.AccountAuthorizeRequest);
        var redirect = (await client.ReadAsync(response, Contract.AccountAuthorizeResponse)).RedirectUrl;
        foreach (var part in new[] { "Calendars", "Contacts", "Tasks" })
        {
            Assert.Contains($"graph.microsoft.com%2F{part}.ReadWrite", redirect, StringComparison.Ordinal);
        }

        using var back = await client.Browser.GetAsync(new Uri(server.Identity.Agree(redirect, address)).PathAndQuery, TestContext.Current.CancellationToken);
        Assert.Equal("/mail?linked=ok", back.Headers.Location?.OriginalString);
        var account = (await client.GetAsync("accounts", Contract.AccountListResponse)).Items.Single(account => account.Address == address);
        Assert.True(account.Capabilities.Calendar);
        return new(server, client, address) { Scope = new(client.User.Scope.PrincipalId, new(account.Id)) };
    }

    public Task SynchronizeAsync() => server.Services.GetRequiredService<IGroupwareEngine>().SynchronizeAsync(Scope, TestContext.Current.CancellationToken);

    /// <summary>Method, path and members of everything that was changed at Microsoft since the last time.</summary>
    public IReadOnlyList<string> TakeChanges()
    {
        var all = server.Graph.Changes.Where(change => change.Address == address).Select(change => change.Change).ToArray();
        var fresh = all[_taken..];
        _taken = all.Length;
        return fresh;
    }

    private int _taken;

    /// <summary>All calendars and lists of the account, as soon as they have been read once.</summary>
    public async Task<IReadOnlyList<CalendarSummary>> ReadCalendarsAsync()
    {
        IReadOnlyList<CalendarSummary> found = [];
        await EventuallyAsync(async () => (found = [.. (await client.GetAsync("calendars", Contract.CalendarListResponse)).Items.Where(item => item.AccountId == Scope.AccountId.Value)]).Count > 1 && found.All(item => item.IsLoaded));
        return found;
    }

    /// <summary>Longer than a minute, because what fails once in passing comes with the next round.</summary>
    public static async Task EventuallyAsync(Func<Task<bool>> condition)
    {
        for (var attempt = 0; !await condition(); attempt++)
        {
            Assert.True(attempt < 450, "It has not happened in time.");
            await Task.Delay(200, TestContext.Current.CancellationToken);
        }
    }
}
