using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Cowlook.Contracts;
using Cowlook.Core.Identifiers;
using Cowlook.Persistence;
using Cowlook.Server.Services.Groupware;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static Cowlook.Integration.Tests.GroupwareClient;

namespace Cowlook.Integration.Tests;

/// <summary>Calendars of Outlook.com through Microsoft Graph (architecture/13, 6.7), against a stand-in that follows its documentation.</summary>
public sealed class OutlookCalendarTests(CowlookServer server)
{
    private static readonly CowlookJsonContext Contract = CowlookJsonContext.Default;
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;
    private readonly string _other = $"{Guid.NewGuid():N}@example.test";

    [Fact]
    public async Task Events_come_are_changed_in_part_and_go()
    {
        var plain = Event("Already there", "2027-01-04T09:00:00", "2027-01-04T10:00:00");
        plain["onlineMeeting"] = new JsonObject { ["joinUrl"] = "https://teams.example/join" };
        server.Graph.Add(_other, plain);
        server.Graph.Add(_other, Event("Second", "2027-01-05T09:00:00", "2027-01-05T10:00:00"));
        server.Graph.Add(_other, Event("Third", "2027-01-06T09:00:00", "2027-01-06T10:00:00"));
        using var client = await OpenAsync(server);
        var (account, calendar) = await LinkAsync(client);
        Assert.Equal(("Calendar", true, true, false, false), (calendar.Name, calendar.CanWrite, calendar.CanInvite, calendar.HoldsTasks, calendar.IsDefault));
        await EventuallyAsync(async () => (await ListAsync(client)).Select(item => item.Title).SequenceEqual(["Already there", "Second", "Third"]));
        var first = (await ListAsync(client))[0];
        Assert.Equal(("2027-01-04T09:00:00", "W. Europe Standard Time", "Europe/Berlin"), (first.DisplayStart, (string?)server.Graph.Find(_other, "Already there")!["start"]!["timeZone"], first.Start.Zone));

        // Only what somebody has changed is sent. The rest of the meeting is richer over there than here.
        await client.ChangeEventAsync(first.EventId, new(new(Title: "Renamed"), "Europe/Berlin"));
        Assert.Equal("PATCH events subject", LastChange());
        Assert.NotNull(server.Graph.Find(_other, "Renamed")!["onlineMeeting"]);

        // Somebody else changes it a moment before.
        server.Graph.Find(_other, "Renamed")!["location"] = new JsonObject { ["displayName"] = "Room 7" };
        server.Graph.Find(_other, "Renamed")!["changeKey"] = "changed by a phone";
        var changed = await client.ChangeEventAsync(first.EventId, new(new(Start: At("2027-01-04T14:00:00"), End: At("2027-01-04T15:00:00")), "Europe/Berlin"));
        Assert.Equal(("Room 7", "2027-01-04T14:00:00"), (changed.Event.Summary.Location, changed.Event.Summary.DisplayStart));

        var made = await CreateAsync(client, calendar, new(Day(2027, 1, 7), Day(2027, 1, 9), "Trip", Reminders: [new(MinutesBefore: 60)]));
        Assert.Equal((true, "2027-01-07"), (made.Summary.IsAllDay, ((string)server.Graph.Find(_other, "Trip")!["start"]!["dateTime"]!)[..10]));
        Assert.Equal(60, Assert.Single(made.Reminders).MinutesBefore);
        await client.DeleteAsync($"events/{made.Summary.EventId}");
        Assert.Null(server.Graph.Find(_other, "Trip"));

        // What is deleted elsewhere goes here too, and a token that ends is replaced without a word.
        server.Identity.EndAccessTokens(_other);
        server.Graph.Remove(_other, "Second");
        await SynchronizeAsync(account);
        Assert.Equal(["Renamed", "Third"], (await ListAsync(client)).OrderBy(item => item.DisplayStart).Select(item => item.Title));
    }

    [Fact]
    public async Task A_series_keeps_its_changed_and_its_cancelled_occurrences()
    {
        using var client = await OpenAsync(server);
        var (account, calendar) = await LinkAsync(client);
        var made = await CreateAsync(client, calendar, new(At("2027-01-04T09:00:00"), At("2027-01-04T10:00:00"), "Stand-up", Recurrence: new(new("daily"), Count: 5)));
        Assert.Equal(["2027-01-04", "2027-01-05", "2027-01-06", "2027-01-07", "2027-01-08"], await DaysAsync());

        var second = (await ListAsync(client))[1];
        await client.ChangeEventAsync(second.EventId, new(new(Title: "Longer", End: At("2027-01-05T11:00:00"), Start: At("2027-01-05T09:00:00")), "Europe/Berlin", "this", second.OccurrenceKey));
        Assert.Equal("PATCH events subject,end,start,isAllDay", LastChange());
        var third = (await ListAsync(client))[2];
        await client.DeleteAsync($"events/{third.EventId}?scope=this&occurrenceKey={Uri.EscapeDataString(third.OccurrenceKey!)}");
        await CheckAsync();

        // The same after everything was read anew.
        await SynchronizeAsync(account);
        await CheckAsync();

        // The rest of the series becomes one of its own.
        var last = (await ListAsync(client))[^1];
        await client.ChangeEventAsync(last.EventId, new(new(Title: "New team"), "Europe/Berlin", "following", last.OccurrenceKey, NewEventId: Guid.CreateVersion7()));
        Assert.Equal(["Stand-up", "Longer", "Stand-up", "New team"], (await ListAsync(client)).Select(item => item.Title));

        async Task<IEnumerable<string>> DaysAsync() => (await ListAsync(client)).Select(item => item.DisplayStart[..10]);

        async Task CheckAsync()
        {
            Assert.Equal([("Stand-up", "2027-01-04T10:00:00"), ("Longer", "2027-01-05T11:00:00"), ("Stand-up", "2027-01-07T10:00:00"), ("Stand-up", "2027-01-08T10:00:00")],
                (await ListAsync(client)).Select(item => (item.Title, item.DisplayEnd)));
        }
    }

    [Fact]
    public async Task An_invitation_is_answered_where_the_service_has_entered_it()
    {
        using var client = await OpenAsync(server);
        var (account, _) = await LinkAsync(client);
        var letter = Invitations.Letter("REQUEST", _other, "meeting-from-ann", "Budget");
        await server.Mail.DeliverAsync(_other, "INBOX", letter);
        (await client.Browser.PostAsync($"api/v1/accounts/{account.AccountId.Value}/actions/sync", null, _token)).Dispose();
        var message = Guid.Empty;
        await EventuallyAsync(async () => (message = await server.Services.InScopeAsync(client.User.Scope, services => services.GetRequiredService<CowlookDbContext>().MessageDetails
            .Where(row => row.InternetMessageId == letter.MessageId).Select(row => row.MessageId).FirstOrDefaultAsync(_token))) != Guid.Empty);

        // The message is here before the service has entered the meeting. Making it here would invite everybody again.
        using (var early = await client.SendAsync("POST", $"messages/{message}/invitation/actions/respond", new("accepted", "UTC"), Contract.InvitationAnswerRequest))
        {
            await early.AssertProblemAsync(503, ProblemCodes.ProviderUnreachable);
        }

        var item = Event("Budget", "2027-01-04T10:00:00", "2027-01-04T11:00:00");
        (item["iCalUId"], item["isOrganizer"], item["responseStatus"]) = ("meeting-from-ann", false, new JsonObject { ["response"] = "notResponded" });
        item["organizer"] = Person("ann@example.org", "Ann");
        item["attendees"] = new JsonArray(new JsonObject { ["type"] = "required", ["emailAddress"] = Person(_other, "Olive")["emailAddress"]!.DeepClone(), ["status"] = new JsonObject { ["response"] = "none" } });
        server.Graph.Add(_other, item);
        var card = await client.SendAsync("POST", $"messages/{message}/invitation/actions/respond", new("accepted", "UTC"), Contract.InvitationAnswerRequest, Contract.InvitationCard);
        Assert.Equal(("accepted", "accepted"), (card.MyResponse, (string?)server.Graph.Find(_other, "Budget")!["responseStatus"]!["response"]));
        Assert.Equal(["POST events/accept sendResponse"], server.Graph.Changes.Where(change => change.Address == _other).Select(change => change.Change));

        // It is somebody else's meeting. A declined one leaves the calendar.
        var row = Assert.Single(await ListAsync(client));
        Assert.Equal((false, true, "accepted"), (row.CanEdit, row.CanRespond, row.MyResponse));
        await client.SendAsync("POST", $"events/{row.EventId}/actions/respond", new("declined", "UTC"), Contract.EventAnswerRequest, Contract.EventChangeResponse);
        Assert.Null(server.Graph.Find(_other, "Budget"));
        await SynchronizeAsync(account);
        Assert.Empty(await ListAsync(client));
    }

    [Fact]
    public async Task Calendars_are_made_renamed_and_deleted_there()
    {
        using var client = await OpenAsync(server);
        var (account, _) = await LinkAsync(client);
        var request = new CalendarCreateRequest(Guid.CreateVersion7(), account.AccountId.Value, "Work", HoldsTasks: false);
        var made = await client.SendAsync("POST", "calendars", request, Contract.CalendarCreateRequest, Contract.CalendarSummary);
        Assert.Equal((request.Id, "Work", true, false), (made.Id, made.Name, made.CanManage, made.HoldsTasks));
        var renamed = await client.SendAsync("PATCH", $"calendars/{made.Id}", new(Name: "Job"), Contract.CalendarChangeRequest, Contract.CalendarSummary);
        Assert.Equal("Job", renamed.Name);
        await SynchronizeAsync(account);
        await client.DeleteAsync($"calendars/{made.Id}");
        Assert.Equal(["POST calendars name", "PATCH calendars name", "DELETE calendars"], server.Graph.Changes.Where(change => change.Address == _other).Select(change => change.Change));

        // Lists of tasks are somewhere else at Microsoft.
        using var refused = await client.SendAsync("POST", "calendars", new(Guid.CreateVersion7(), account.AccountId.Value, "Things", HoldsEvents: false), Contract.CalendarCreateRequest);
        await refused.AssertProblemAsync(422, ProblemCodes.UnsupportedByAccount);
    }

    private string LastChange() => server.Graph.Changes.Last(change => change.Address == _other).Change;

    private static JsonObject Event(string subject, string start, string end) => new()
    {
        ["subject"] = subject, ["isAllDay"] = false, ["showAs"] = "busy", ["sensitivity"] = "normal", ["isReminderOn"] = false, ["location"] = new JsonObject { ["displayName"] = "" },
        ["body"] = new JsonObject { ["contentType"] = "text", ["content"] = "" }, ["attendees"] = new JsonArray(), ["categories"] = new JsonArray(),
        ["start"] = new JsonObject { ["dateTime"] = start, ["timeZone"] = "W. Europe Standard Time" }, ["end"] = new JsonObject { ["dateTime"] = end, ["timeZone"] = "W. Europe Standard Time" }
    };

    private static JsonObject Person(string address, string name) => new() { ["emailAddress"] = new JsonObject { ["address"] = address, ["name"] = name } };

    private async Task<(AccountScope Account, CalendarSummary Calendar)> LinkAsync(GroupwareClient client)
    {
        using var response = await client.SendAsync("POST", "accounts/actions/authorize", new("outlook"), Contract.AccountAuthorizeRequest);
        var address = (await client.ReadAsync(response, Contract.AccountAuthorizeResponse)).RedirectUrl;
        Assert.Contains("graph.microsoft.com%2FCalendars.ReadWrite", address, StringComparison.Ordinal);
        using var back = await client.Browser.GetAsync(new Uri(server.Identity.Agree(address, _other)).PathAndQuery, _token);
        Assert.Equal("/mail?linked=ok", back.Headers.Location?.OriginalString);
        var account = (await client.GetAsync("accounts", Contract.AccountListResponse)).Items.Single(account => account.Address == _other);
        Assert.True(account.Capabilities.Calendar);
        CalendarSummary? calendar = null;
        await EventuallyAsync(async () => (calendar = (await client.GetAsync("calendars", Contract.CalendarListResponse)).Items.FirstOrDefault(item => item.AccountId == account.Id && item.IsLoaded)) is not null);
        return (new(client.User.Scope.PrincipalId, new(account.Id)), calendar!);
    }

    private Task SynchronizeAsync(AccountScope account) => server.Services.GetRequiredService<IGroupwareEngine>().SynchronizeAsync(account, _token);

    private static async Task<EventDetail> CreateAsync(GroupwareClient client, CalendarSummary calendar, EventDraft draft) => (await client.SendAsync("POST", "events",
        new EventCreateRequest(Guid.CreateVersion7(), calendar.Id, draft, "Europe/Berlin"), Contract.EventCreateRequest, Contract.EventChangeResponse)).Event;

    private static async Task<IReadOnlyList<EventSummary>> ListAsync(GroupwareClient client) => (await client.QueryAsync("2027-01-01T00:00:00Z", "2027-02-01T00:00:00Z")).Items;

    private static async Task EventuallyAsync(Func<Task<bool>> condition)
    {
        for (var attempt = 0; !await condition(); attempt++)
        {
            Assert.True(attempt < 150, "It has not happened in time.");
            await Task.Delay(200, TestContext.Current.CancellationToken);
        }
    }
}
