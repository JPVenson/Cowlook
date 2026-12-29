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
    public async Task Events_go_to_another_mailbox_and_back_and_meetings_do_not()
    {
        await CalendarSamples.FillAsync(_other, "event", "task", "contact", server.PartnerCalendars);
        using var client = await OpenAsync(server);
        var account = await LinkAsync(client);
        var other = (await ListAsync(client, 2))[1];
        var event1 = await client.CreateEventAsync(new(At("2027-01-05T12:00:00"), At("2027-01-05T13:00:00"), "Wanderer", "Room 1", "Notes", Recurrence: new(new("daily"), Count: 3)));
        var (id, there) = (event1.Summary.EventId, Guid.CreateVersion7());

        Assert.Equal(204, await MoveAsync(id, new(other.Id, there, "Europe/Berlin")));
        Assert.Null(await client.ReadRawAsync(id));
        var raw = await server.PartnerCalendars.GetAsync(_other, $"{_other}/private/{there}.ics");
        Assert.Contains("RRULE:", raw, StringComparison.Ordinal);
        Assert.Contains("LOCATION:Room 1", raw, StringComparison.Ordinal);

        // The answer may have been lost. Neither that nor the next look at the servers makes a second one.
        Assert.Equal(204, await MoveAsync(id, new(other.Id, there, "Europe/Berlin")));
        await client.SynchronizeAsync();
        await SynchronizeAsync(client, account);
        Assert.Equal([(there, account.AccountId.Value, true), (there, account.AccountId.Value, true), (there, account.AccountId.Value, true)],
            (await FindAsync("Wanderer")).Select(item => (item.EventId, item.AccountId, item.CanEdit)));

        // An entry of another program keeps what cowlook does not know. Without a name for it the server chooses one.
        var foreign = Assert.Single(await FindAsync("Private event")).EventId;
        Assert.Equal(204, await MoveAsync(foreign, new(client.Calendar.Id)));
        Assert.Null(await server.PartnerCalendars.GetAsync(_other, $"{_other}/private/event.ics"));
        var back = Assert.Single(await FindAsync("Private event"));
        Assert.Equal(client.Calendar.Id, back.CalendarId);
        Assert.Contains("X-PHONE:keep", await client.ReadRawAsync(back.EventId), StringComparison.Ordinal);

        // Some servers name an organiser although nobody was invited. In the other mailbox the event still belongs to the person.
        var home = await client.FindCalendarPathAsync();
        await server.Calendars.PutAsync(client.User.Address, $"{home}alone.ics", CalendarSamples.Event("alone", "Alone", lines: [$"ORGANIZER:mailto:{client.User.Address}"]));
        await server.Calendars.PutAsync(client.User.Address, $"{home}meeting.ics", CalendarSamples.Event("meeting", "Meeting", lines: [$"ORGANIZER:mailto:{client.User.Address}", "ATTENDEE:mailto:ann@example.org"]));
        await client.SynchronizeAsync();
        Assert.Equal(204, await MoveAsync(Assert.Single(await FindAsync("Alone")).EventId, new(other.Id, Guid.CreateVersion7())));
        Assert.Equal((other.Id, true), (await FindAsync("Alone")).Select(item => (item.CalendarId, item.CanEdit)).Single());
        Assert.Equal(422, await MoveAsync(Assert.Single(await FindAsync("Meeting")).EventId, new(other.Id, Guid.CreateVersion7())));
        Assert.Equal(client.Calendar.Id, Assert.Single(await FindAsync("Meeting")).CalendarId);
        Assert.Equal(404, await MoveAsync(Guid.CreateVersion7(), new(other.Id, Guid.CreateVersion7())));

        async Task<int> MoveAsync(Guid what, ItemMoveRequest request)
        {
            using var response = await client.SendAsync("POST", $"events/{what}/actions/move-event", request, Contract.ItemMoveRequest);
            return (int)response.StatusCode;
        }

        async Task<IReadOnlyList<EventSummary>> FindAsync(string title) => [.. (await client.QueryAsync("2027-01-01T00:00:00Z", "2027-02-01T00:00:00Z")).Items.Where(item => item.Title == title)];
    }

    [Fact]
    public async Task What_somebody_changes_meanwhile_stays_where_it_was()
    {
        await CalendarSamples.CreateCalendarAsync(_other, "work", server.PartnerCalendars);
        await CalendarSamples.CreateBookAsync(_other, "book", server.PartnerCalendars);
        using var client = await OpenAsync(server);
        var account = await LinkAsync(client);
        var other = (await ListAsync(client, 2))[1];
        var made = await client.CreateEventAsync(new(At("2027-01-05T12:00:00"), At("2027-01-05T13:00:00"), "Old"));
        var (id, there) = (made.Summary.EventId, Guid.CreateVersion7());
        var path = $"{await client.FindCalendarPathAsync()}{id}.ics";
        await server.Calendars.PutAsync(client.User.Address, path, CalendarSamples.Event(id.ToString(), "New on the phone"));

        using (var refused = await client.SendAsync("POST", $"events/{id}/actions/move-event", new(other.Id, there), Contract.ItemMoveRequest))
        {
            await refused.AssertProblemAsync(412, ProblemCodes.StateMismatch);
        }

        Assert.Null(await server.PartnerCalendars.GetAsync(_other, $"{_other}/work/{there}.ics"));
        Assert.Contains("New on the phone", await server.Calendars.GetAsync(client.User.Address, path), StringComparison.Ordinal);
        var items = (await client.QueryAsync("2027-01-01T00:00:00Z", "2027-02-01T00:00:00Z")).Items;
        Assert.Equal((id, "New on the phone"), (Assert.Single(items).EventId, items[0].Title));

        // Now cowlook has seen it, so it can go. What a try before has left there is replaced.
        await server.PartnerCalendars.PutAsync(_other, $"{_other}/work/{there}.ics", CalendarSamples.Event(id.ToString(), "Left behind"));
        using (var moved = await client.SendAsync("POST", $"events/{id}/actions/move-event", new(other.Id, there), Contract.ItemMoveRequest))
        {
            Assert.Equal(204, (int)moved.StatusCode);
        }

        Assert.Contains("New on the phone", await server.PartnerCalendars.GetAsync(_other, $"{_other}/work/{there}.ics"), StringComparison.Ordinal);
        await SynchronizeAsync(client, account);
        Assert.Equal([there], (await client.QueryAsync("2027-01-01T00:00:00Z", "2027-02-01T00:00:00Z")).Items.Select(item => item.EventId));
    }

    [Fact]
    public async Task Tasks_and_contacts_go_to_another_mailbox_with_everything()
    {
        await CalendarSamples.FillAsync(_other, "event", "task", "contact", server.PartnerCalendars);
        using var client = await OpenAsync(server);
        var account = await LinkAsync(client);
        var other = (await ListAsync(client, 2))[1];
        var today = new DateOnly(2026, 12, 29);
        var task = await client.CreateTaskAsync(new("Paint", Due: Day(2027, 1, 5), Notes: "Blue", Steps: [new("Buy", false)], MyDay: today));
        var (taskId, newTask) = (task.Summary.TaskId, Guid.CreateVersion7());
        for (var turn = 0; turn < 2; turn++)
        {
            using var moved = await client.SendAsync("POST", $"tasks/{taskId}/actions/move-task", new(other.Id, newTask, "Europe/Berlin"), Contract.ItemMoveRequest);
            Assert.Equal(204, (int)moved.StatusCode);
        }

        var arrived = await client.GetAsync($"tasks/{newTask}", Contract.TaskDetail);
        Assert.Equal((other.Id, account.AccountId.Value, today, "Blue", "Buy"), (arrived.Summary.CalendarId, arrived.Summary.AccountId, arrived.Summary.MyDay, arrived.Notes, Assert.Single(arrived.Steps).Title));
        Assert.Null(await client.ReadRawAsync(taskId));

        var books = await ListBooksAsync(client, 2);
        await EventuallyAsync(async () => (await QueryAsync(books[1].Id)).Count == 1);
        var person = Assert.Single(await QueryAsync(books[1].Id));
        var newId = Guid.CreateVersion7();
        Assert.Equal((204, 204), (await MoveAsync(person.ContactId, new(books[0].Id, newId)), await MoveAsync(person.ContactId, new(books[0].Id, newId))));
        Assert.Empty(await QueryAsync(books[1].Id));
        Assert.Equal([newId], (await QueryAsync(books[0].Id)).Select(contact => contact.ContactId));
        Assert.Null(await server.PartnerCalendars.GetAsync(_other, $"{_other}/book/contact.vcf"));
        Assert.Contains("X-PHONE:keep", await server.Calendars.GetAsync(client.User.Address, $"{await client.FindAddressBookPathAsync()}{newId}.vcf"), StringComparison.Ordinal);

        // A list names people of its own book.
        var list = await client.SendAsync("POST", "contacts", new(Guid.CreateVersion7(), books[0].Id, new(DisplayName: "Team", Members: [new(null, "ann@example.org")])), Contract.ContactCreateRequest, Contract.ContactDetail);
        Assert.Equal((422, 404), (await MoveAsync(list.Summary.ContactId, new(books[1].Id, Guid.CreateVersion7())), await MoveAsync(Guid.CreateVersion7(), new(books[1].Id, Guid.CreateVersion7()))));

        async Task<int> MoveAsync(Guid what, ContactMoveRequest request)
        {
            using var response = await client.SendAsync("POST", $"contacts/{what}/actions/move-contact", request, Contract.ContactMoveRequest);
            return (int)response.StatusCode;
        }

        async Task<IReadOnlyList<ContactSummary>> QueryAsync(Guid book) => (await client.SendAsync("POST", "contacts/query", new([book]), Contract.ContactQuery, Contract.ContactWindow)).Items;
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
