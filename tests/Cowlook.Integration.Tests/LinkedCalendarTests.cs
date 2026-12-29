using System.Net.Http.Json;
using Cowlook.Contracts;
using Cowlook.Core.Identifiers;
using Cowlook.Persistence;
using Cowlook.Server.Services.Groupware;
using Cowlook.Server.Services.Sync;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static Cowlook.Integration.Tests.GroupwareClient;

namespace Cowlook.Integration.Tests;

/// <summary>Calendars, tasks and contacts that come with a mailbox of another server (WP-504).</summary>
public sealed class LinkedCalendarTests(CowlookServer server)
{
    private static readonly CowlookJsonContext Contract = CowlookJsonContext.Default;
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;
    private readonly string _other = $"{Guid.NewGuid():N}@example.test";

    [Fact]
    public async Task An_added_mailbox_brings_its_calendars_and_each_server_sees_its_own_people_only()
    {
        await CalendarSamples.FillAsync(_other, "event", "task", "contact", server.PartnerCalendars);
        using var client = await OpenAsync(server);
        var account = await LinkAsync(client);

        // The own calendar stays the usual one, and stands first.
        var calendars = await ListAsync(client, 2);
        Assert.Equal([client.Calendar.AccountId, account.AccountId.Value], calendars.Select(calendar => calendar.AccountId));
        Assert.Equal([true, false], calendars.Select(calendar => calendar.IsDefault));
        Assert.Equal([true, false], calendars.Select(calendar => calendar.IsDefaultTaskList));
        var other = calendars[1];
        await EventuallyAsync(async () => (await client.QueryAsync("2027-01-04T00:00:00Z", "2027-01-05T00:00:00Z")).Items is [{ Title: "Private event" }]);
        Assert.Equal(["Private task"], (await client.QueryTasksAsync(new(new DateOnly(2026, 12, 29)))).Items.Select(task => task.Title));

        // What is made there is there.
        var made = await client.SendAsync("POST", "events", new(Guid.CreateVersion7(), other.Id, new(At("2027-01-04T12:00:00"), At("2027-01-04T13:00:00"), "Lunch"), "Europe/Berlin"),
            Contract.EventCreateRequest, Contract.EventChangeResponse);
        Assert.Contains("SUMMARY:Lunch", await server.PartnerCalendars.GetAsync(_other, $"{_other}/private/{made.Event.Summary.EventId}.ics"));

        // One usual calendar for all accounts together. The next look at either server changes nothing about it.
        await ChooseAsync(client, other.Id, isDefault: true);
        await SynchronizeAsync(client, account);
        Assert.Equal([false, true], (await ListAsync(client, 2)).Select(calendar => calendar.IsDefault));
        var books = await ListBooksAsync(client, 2);
        Assert.Equal([true, false], books.Select(book => book.IsDefault));
        await client.SendAsync("PATCH", $"address-books/{books[1].Id}", new(IsDefault: true), Contract.AddressBookChangeRequest, Contract.AddressBookSummary);
        await SynchronizeAsync(client, account);
        Assert.Equal([false, true], (await ListBooksAsync(client, 2)).Select(book => book.IsDefault));

        // With the mailbox everything goes, except at the server.
        await client.DeleteAsync($"accounts/{account.AccountId.Value}");
        await client.SynchronizeAsync();
        var left = Assert.Single(await ListAsync(client, 1));
        Assert.Equal((client.Calendar.Id, true, true), (left.Id, left.IsDefault, left.IsDefaultTaskList));
        Assert.True(Assert.Single(await ListBooksAsync(client, 1)).IsDefault);
        Assert.NotNull(await server.PartnerCalendars.GetAsync(_other, $"{_other}/private/event.ics"));

        Assert.Equal((true, false), (await server.Calendars.HasSeenAsync(client.User.Address), await server.Calendars.HasSeenAsync(_other)));
        Assert.Equal((false, true), (await server.PartnerCalendars.HasSeenAsync(client.User.Address), await server.PartnerCalendars.HasSeenAsync(_other)));
    }

    [Fact]
    public async Task An_invitation_to_an_added_mailbox_goes_into_its_calendar()
    {
        await CalendarSamples.CreateCalendarAsync(_other, "work", server.PartnerCalendars);
        using var client = await OpenAsync(server);
        var account = await LinkAsync(client);
        var other = (await ListAsync(client, 2))[1];
        var letter = Invitations.Letter("REQUEST", _other, "meeting", "Budget");
        await server.Mail.DeliverAsync(_other, "INBOX", letter);
        (await client.Browser.PostAsync($"api/v1/accounts/{account.AccountId.Value}/actions/sync", null, _token)).Dispose();
        var message = Guid.Empty;
        await EventuallyAsync(async () => (message = await server.Services.InScopeAsync(client.User.Scope, services => services.GetRequiredService<CowlookDbContext>().MessageDetails
            .Where(row => row.InternetMessageId == letter.MessageId).Select(row => row.MessageId).FirstOrDefaultAsync(_token))) != Guid.Empty);

        var card = await client.GetAsync($"messages/{message}/invitation?zone=Europe/Berlin", Contract.InvitationCard);
        Assert.Equal((true, "new"), (card.IsInvited, card.State));
        using (var refused = await client.SendAsync("POST", $"messages/{message}/invitation/actions/respond", new("accepted", "UTC", client.Calendar.Id), Contract.InvitationAnswerRequest))
        {
            await refused.AssertProblemAsync(404, ProblemCodes.NotFound);
        }

        card = await client.SendAsync("POST", $"messages/{message}/invitation/actions/respond", new("accepted", "UTC"), Contract.InvitationAnswerRequest, Contract.InvitationCard);
        Assert.Equal(("accepted", other.Id), (card.MyResponse, card.CalendarId));
        Assert.Contains("PARTSTAT=ACCEPTED", await server.PartnerCalendars.GetAsync(_other, $"{_other}/work/{card.EventId}.ics"));
    }

    [Fact]
    public async Task Calendars_go_on_after_one_account_has_stopped()
    {
        using var client = await OpenAsync(server);
        var account = await LinkAsync(client);
        await ListAsync(client, 2);
        var engine = server.Services.GetRequiredService<GroupwareEngine>();
        var mail = server.Services.GetRequiredService<IMailboxEngine>();
        await mail.DropAsync(client.User.Account);
        Assert.Equal(("stopped", "stopped"), (engine.GetActivity(client.User.Account.AccountId).State, mail.GetActivity(client.User.Account.AccountId).Sync));

        // The other one still runs, and that must not keep this one from starting again.
        mail.NotePresence(client.User.Scope);
        await EventuallyAsync(() => Task.FromResult(engine.GetActivity(client.User.Account.AccountId).State == "current" && mail.GetActivity(client.User.Account.AccountId).Sync != "stopped"));
        Assert.NotEqual("stopped", engine.GetActivity(account.AccountId).State);
    }

    private async Task<AccountScope> LinkAsync(GroupwareClient client)
    {
        var request = new AccountLinkRequest(Guid.CreateVersion7(), "partner", _other, MailServer.Password);
        var known = await client.SendAsync("POST", "accounts", request, Contract.AccountLinkRequest, Contract.AccountListResponse);
        Assert.True(known.Items.Single(account => account.Id == request.Id).Capabilities.Calendar);
        return new(client.User.Scope.PrincipalId, new(request.Id));
    }

    private async Task SynchronizeAsync(GroupwareClient client, AccountScope account)
    {
        await client.SynchronizeAsync();
        await server.Services.GetRequiredService<IGroupwareEngine>().SynchronizeAsync(account, _token);
    }

    private static Task<CalendarSummary> ChooseAsync(GroupwareClient client, Guid calendar, bool isDefault) =>
        client.SendAsync("PATCH", $"calendars/{calendar}", new(IsDefault: isDefault), Contract.CalendarChangeRequest, Contract.CalendarSummary);

    private static async Task<IReadOnlyList<CalendarSummary>> ListAsync(GroupwareClient client, int count)
    {
        IReadOnlyList<CalendarSummary> found = [];
        await EventuallyAsync(async () => (found = (await client.GetAsync("calendars", Contract.CalendarListResponse)).Items).Count == count && found.All(calendar => calendar.IsLoaded));
        return found;
    }

    private static async Task<IReadOnlyList<AddressBookSummary>> ListBooksAsync(GroupwareClient client, int count)
    {
        IReadOnlyList<AddressBookSummary> found = [];
        await EventuallyAsync(async () => (found = (await client.GetAsync("address-books", Contract.AddressBookListResponse)).Items).Count == count);
        return found;
    }

    private static async Task EventuallyAsync(Func<Task<bool>> condition)
    {
        for (var attempt = 0; !await condition(); attempt++)
        {
            Assert.True(attempt < 150, "It has not happened in time.");
            await Task.Delay(200, TestContext.Current.CancellationToken);
        }
    }
}
