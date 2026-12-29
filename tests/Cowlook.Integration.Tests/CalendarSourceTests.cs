using System.Net;
using System.Text;
using Cowlook.Contracts;
using Cowlook.Core.Repositories;
using Cowlook.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static Cowlook.Integration.Tests.ClientTests;
using static Cowlook.Integration.Tests.GroupwareClient;

namespace Cowlook.Integration.Tests;

/// <summary>Calendars from the web and from other servers beside those of the account (architecture/09, section 12).</summary>
public sealed class CalendarSourceTests(CowlookServer server)
{
    private const string Start = "2027-01-01T00:00:00Z";
    private const string End = "2027-02-01T00:00:00Z";

    private static readonly CowlookJsonContext Contract = CowlookJsonContext.Default;
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_calendar_from_the_web_is_shown_and_followed()
    {
        var file = Feed("Holidays", Entry("a", "New Year"), Entry("b", "Epiphany", "BEGIN:VALARM\nACTION:DISPLAY\nTRIGGER:-PT15M\nEND:VALARM"), Entry("c", "Carnival"));
        await using var web = await WebServer.StartAsync(http =>
        {
            http.Response.Headers.ETag = $"\"{file.GetHashCode(StringComparison.Ordinal)}\"";
            http.Response.StatusCode = http.Request.Headers.IfNoneMatch == http.Response.Headers.ETag ? 304 : 200;
            return http.Response.StatusCode == 304 ? Task.CompletedTask : http.Response.WriteAsync(file);
        });
        using var client = await OpenAsync(server);
        var request = Web(client, web, "secret-token/holidays.ics?key=hidden");
        var source = await AddAsync(client, request);
        Assert.Equal((request.Id, "web", "Holidays", "127.0.0.1", null), (source.Id, source.Kind, source.Name, source.Host, source.Problem));
        Assert.Equal(source.Id, (await AddAsync(client, request)).Id);
        await client.SynchronizeAsync();

        var list = await ListAsync(client);
        var calendar = Assert.Single(list.Items, item => item.SourceId == source.Id);
        Assert.Equal((source.Id, "Holidays", "subscription", "read", true), (calendar.Id, calendar.Name, calendar.Kind, calendar.Access, calendar.IsLoaded));
        Assert.Equal((false, false, false, false), (calendar.CanWrite, calendar.CanManage, calendar.RemindersEnabled, calendar.IsDefault));
        Assert.NotNull(Assert.Single(list.Sources).ReadAt);
        var before = (await client.QueryAsync(Start, End)).Items;
        Assert.Equal(["Carnival", "Epiphany", "New Year"], before.Select(item => item.Title).Order());
        Assert.All(before, item => Assert.False(item.CanEdit));

        // The address holds a secret. Neither the answers nor the store may tell it.
        Assert.DoesNotContain("secret-token", await client.Browser.GetStringAsync("api/v1/calendars", _token), StringComparison.Ordinal);
        await server.Services.InScopeAsync(client.User.Scope, async services =>
        {
            var row = await services.GetRequiredService<CowlookDbContext>().CalendarSources.AsNoTracking().SingleAsync(_token);
            Assert.DoesNotContain("secret-token", Encoding.Latin1.GetString(row.ProtectedAccess), StringComparison.Ordinal);
        });

        // Nobody is asked again before it is time, and then only for what is new.
        var visits = web.Requests.Count;
        await client.SynchronizeAsync();
        Assert.Equal(visits, web.Requests.Count);
        await SynchronizeSourcesAsync(client);
        Assert.Equal((visits + 1, $"\"{file.GetHashCode(StringComparison.Ordinal)}\""), (web.Requests.Count, web.Requests.Last().KnownVersion));

        // The file is written anew with every change, so the time in it says nothing about an entry.
        file = Feed("Holidays", Entry("a", "New Year"), Entry("b", "Three Kings")).Replace("DTSTAMP:20261201T080000Z", "DTSTAMP:20261228T080000Z", StringComparison.Ordinal);
        await SynchronizeSourcesAsync(client);
        var after = (await client.QueryAsync(Start, End)).Items;
        Assert.Equal(["New Year", "Three Kings"], after.Select(item => item.Title).Order());
        Assert.Equal(before.Single(item => item.Title == "New Year").Etag, after.Single(item => item.Title == "New Year").Etag);
        Assert.Equal(before.Single(item => item.Title == "Epiphany").EventId, after.Single(item => item.Title == "Three Kings").EventId);

        await client.DeleteAsync($"calendar-sources/{source.Id}");
        list = await ListAsync(client);
        Assert.Equal((client.Calendar.Id, 0), (Assert.Single(list.Items).Id, list.Sources.Count));
        await client.SynchronizeAsync();
        Assert.Empty((await client.QueryAsync(Start, End)).Items);
    }

    [Fact]
    public async Task A_source_that_fails_keeps_its_calendar_and_disturbs_nobody()
    {
        var (status, wait) = (200, TimeSpan.Zero);
        await using var web = await WebServer.StartAsync(async http =>
        {
            await Task.Delay(wait, http.RequestAborted);
            http.Response.StatusCode = status;
            await http.Response.WriteAsync(status == 200 ? Feed("Club", Entry("a", "Meeting")) : "");
        });
        using var client = await OpenAsync(server);
        var source = await AddAsync(client, Web(client, web, "club.ics") with { Name = "My club" });
        await client.SynchronizeAsync();

        status = 500;
        await DavServer.Current.PutAsync(client.User.Address, await client.FindCalendarPathAsync() + "own.ics", CalendarSamples.Event("own", "Own event"));
        await SynchronizeSourcesAsync(client);
        var list = await ListAsync(client);
        var failed = Assert.Single(list.Sources);
        Assert.Equal(("My club", ProblemCodes.ProviderUnreachable, "current"), (failed.Name, failed.Problem, Assert.Single(list.Accounts).State));
        Assert.Equal(["Calendar", "My club"], list.Items.Select(item => item.Name));
        Assert.Equal(["Meeting", "Own event"], (await client.QueryAsync(Start, End)).Items.Select(item => item.Title).Order());

        // It is not asked again at once.
        var visits = web.Requests.Count;
        await client.SynchronizeAsync();
        Assert.Equal(visits, web.Requests.Count);

        status = 200;
        await SynchronizeSourcesAsync(client);
        Assert.Null(Assert.Single((await ListAsync(client)).Sources).Problem);
        Assert.Equal(source.Id, Assert.Single((await ListAsync(client)).Items, item => item.SourceId is not null).Id);
    }

    [Theory]
    [InlineData("web", "page", ProblemCodes.NoCalendar, 422)]
    [InlineData("web", "missing", ProblemCodes.NoCalendar, 422)]
    [InlineData("web", "locked", ProblemCodes.CredentialsRefused, 422)]
    [InlineData("web", "broken", ProblemCodes.ProviderUnreachable, 503)]
    [InlineData("web", "loop", ProblemCodes.NoCalendar, 422)]
    [InlineData("web", "large", ProblemCodes.LimitExceeded, 422)]
    [InlineData("server", "locked", ProblemCodes.CredentialsRefused, 422)]
    [InlineData("server", "page", ProblemCodes.NoCalendar, 422)]
    [InlineData("server", "missing", ProblemCodes.NoCalendar, 422)]
    public async Task What_cannot_be_read_is_not_added(string kind, string path, string code, int status)
    {
        await using var web = await WebServer.StartAsync(async http =>
        {
            http.Response.StatusCode = http.Request.Path.Value!.TrimEnd('/') switch { "/page" => 200, "/large" => 200, "/locked" => 401, "/broken" => 502, "/loop" => 302, _ => 404 };
            http.Response.Headers.Location = "/loop";
            await http.Response.WriteAsync(http.Request.Path == "/large" ? "BEGIN:VCALENDAR\r\n" + new string('x', 11 * 1024 * 1024) : "<html>Hello</html>");
        });
        using var client = await OpenAsync(server);
        using var refused = await client.SendAsync("POST", "calendar-sources", new(Guid.CreateVersion7(), client.Calendar.AccountId, kind, new Uri(web.Address, path).AbsoluteUri, null, "bob", "wrong"),
            Contract.CalendarSourceCreateRequest);
        await refused.AssertProblemAsync(status, code);
        Assert.Empty((await ListAsync(client)).Sources);
        Assert.All(web.Requests, request => Assert.Equal(kind == "web", request.Authorization is null));
    }

    [Theory]
    [InlineData("web", "ftp://calendar.example/a.ics", "/address")]
    [InlineData("web", "https://ann:secret@calendar.example/a.ics", "/address")]
    [InlineData("server", "http://calendar.example/", "/address")]
    [InlineData("server", "https://calendar.example/", "/userName", null)]
    [InlineData("server", "https://calendar.example/", "/password", "ann")]
    public async Task What_makes_no_sense_is_refused_without_a_request(string kind, string address, string place, string? userName = "ann")
    {
        using var client = await OpenAsync(server);
        using var refused = await client.SendAsync("POST", "calendar-sources", new(Guid.CreateVersion7(), client.Calendar.AccountId, kind, address, null, userName), Contract.CalendarSourceCreateRequest);
        Assert.Equal([place], (await refused.AssertProblemAsync(400, ProblemCodes.ValidationFailed)).Pointers());
    }

    [Theory]
    [InlineData("https://10.0.0.1/a.ics")]
    [InlineData("https://169.254.169.254/latest")]
    [InlineData("https://[fd00::1]/a.ics")]
    public async Task What_is_around_the_server_cannot_be_reached(string address)
    {
        using var client = await OpenAsync(server);
        foreach (var kind in new[] { "web", "server" })
        {
            using var refused = await client.SendAsync("POST", "calendar-sources", new(Guid.CreateVersion7(), client.Calendar.AccountId, kind, address, null, "ann", "secret"), Contract.CalendarSourceCreateRequest);
            await refused.AssertProblemAsync(503, ProblemCodes.ProviderUnreachable);
        }
    }

    [Fact]
    public async Task Calendars_of_another_server_are_read_and_written()
    {
        var other = $"{Guid.NewGuid():N}@elsewhere.test";
        await CalendarSamples.CreateCalendarAsync(other, "home");
        await CalendarSamples.CreateCalendarAsync(other, "team");
        await DavServer.Current.PutAsync(other, $"{other}/home/dinner.ics", CalendarSamples.Event("dinner", "Dinner"));
        using var client = await OpenAsync(server);
        var source = await AddAsync(client, Server(client, DavServer.Current.BaseUrl, other));
        Assert.Equal(("server", "127.0.0.1", other), (source.Kind, source.Host, source.UserName));
        await client.SynchronizeAsync();

        var list = await ListAsync(client);
        var home = Assert.Single(list.Items, item => item.Name == "home");
        var team = Assert.Single(list.Items, item => item.Name == "team");
        Assert.All([home, team], calendar => Assert.Equal((source.Id, "external", true, false, false, true, false), (calendar.SourceId, calendar.Kind, calendar.CanWrite, calendar.CanManage,
            calendar.CanInvite, calendar.RemindersEnabled, calendar.IsDefault)));
        Assert.True(list.Items.Single(item => item.Id == client.Calendar.Id).IsDefault);
        var dinner = Assert.Single((await client.QueryAsync(Start, End)).Items);
        Assert.Equal((home.Id, true), (dinner.CalendarId, dinner.CanEdit));

        // What is written here is there, and the other way round.
        await client.ChangeEventAsync(dinner.EventId, new(new(Title: "Late dinner"), "Europe/Berlin"));
        Assert.Contains("SUMMARY:Late dinner", await DavServer.Current.GetAsync(other, $"{other}/home/dinner.ics"), StringComparison.Ordinal);
        var created = (await client.SendAsync("POST", "events", new(Guid.CreateVersion7(), team.Id, new(Day(2027, 1, 5), Day(2027, 1, 6), "Trip"), "Europe/Berlin"),
            Contract.EventCreateRequest, Contract.EventChangeResponse)).Event;
        Assert.Contains("SUMMARY:Trip", await DavServer.Current.GetAsync(other, $"{other}/team/{created.Summary.EventId}.ics"), StringComparison.Ordinal);
        await DavServer.Current.PutAsync(other, $"{other}/team/phone.ics", CalendarSamples.Event("phone", "From the phone"));
        await SynchronizeSourcesAsync(client);
        Assert.Equal(["From the phone", "Late dinner", "Trip"], (await client.QueryAsync(Start, End)).Items.Select(item => item.Title).Order());
        await client.DeleteAsync($"events/{created.Summary.EventId}");
        Assert.Null(await DavServer.Current.GetAsync(other, $"{other}/team/{created.Summary.EventId}.ics"));

        // The calendars themselves belong to the other server. A name given here stays here.
        var renamed = await client.SendAsync("PATCH", $"calendars/{home.Id}", new(Name: "Family", Color: "#107C10"), Contract.CalendarChangeRequest, Contract.CalendarSummary);
        Assert.Equal(("Family", "#107C10"), (renamed.Name, renamed.Color));
        using (var refused = await client.Browser.DeleteAsync($"api/v1/calendars/{home.Id}", _token))
        {
            await refused.AssertProblemAsync(403, ProblemCodes.PermissionDenied);
        }

        using (var deleted = await DavServer.Current.SendAsync(other, "DELETE", $"{other}/team/"))
        {
            deleted.EnsureSuccessStatusCode();
        }

        await SynchronizeSourcesAsync(client);
        Assert.Equal(["Calendar", "Family"], (await ListAsync(client)).Items.Select(item => item.Name).Order());
        Assert.Equal(["Late dinner"], (await client.QueryAsync(Start, End)).Items.Select(item => item.Title));

        // Whoever removes the source here deletes nothing there.
        await client.DeleteAsync($"calendar-sources/{source.Id}");
        await client.SynchronizeAsync();
        Assert.Empty((await client.QueryAsync(Start, End)).Items);
        Assert.NotNull(await DavServer.Current.GetAsync(other, $"{other}/home/dinner.ics"));
    }

    [Fact]
    public async Task Events_go_from_one_server_to_another_but_meetings_do_not()
    {
        var other = $"{Guid.NewGuid():N}@elsewhere.test";
        await CalendarSamples.CreateCalendarAsync(other, "home");
        await DavServer.Current.PutAsync(other, $"{other}/home/meeting.ics", CalendarSamples.Event("meeting", "Meeting", lines: ["ORGANIZER:mailto:ben@example.org", "ATTENDEE:mailto:ann@example.org"]));
        using var client = await OpenAsync(server);
        await AddAsync(client, Server(client, DavServer.Current.BaseUrl, other));
        await client.SynchronizeAsync();
        var home = Assert.Single((await ListAsync(client)).Items, item => item.Name == "home");
        var wanderer = await client.CreateEventAsync(new(Day(2027, 1, 5), Day(2027, 1, 6), "Wanderer"));
        var path = $"{wanderer.Summary.EventId}.ics";

        Assert.Equal(HttpStatusCode.NoContent, await MoveAsync(wanderer.Summary.EventId, home.Id));
        Assert.Contains("SUMMARY:Wanderer", await DavServer.Current.GetAsync(other, $"{other}/home/{path}"), StringComparison.Ordinal);
        Assert.Null(await client.ReadRawAsync(wanderer.Summary.EventId));
        await SynchronizeSourcesAsync(client);
        Assert.Equal((home.Id, 1), await FindAsync("Wanderer"));

        Assert.Equal(HttpStatusCode.NoContent, await MoveAsync(wanderer.Summary.EventId, client.Calendar.Id));
        Assert.Null(await DavServer.Current.GetAsync(other, $"{other}/home/{path}"));
        await SynchronizeSourcesAsync(client);
        Assert.Equal((client.Calendar.Id, 1), await FindAsync("Wanderer"));

        var meeting = (await client.QueryAsync(Start, End)).Items.Single(item => item.Title == "Meeting");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, await MoveAsync(meeting.EventId, client.Calendar.Id));
        Assert.NotNull(await DavServer.Current.GetAsync(other, $"{other}/home/meeting.ics"));

        async Task<HttpStatusCode> MoveAsync(Guid id, Guid target)
        {
            using var answer = await client.SendAsync("POST", $"events/{id}/actions/move-event", new(target), Contract.ItemMoveRequest);
            return answer.StatusCode;
        }

        async Task<(Guid, int)> FindAsync(string title)
        {
            var found = (await client.QueryAsync(Start, End)).Items.Where(item => item.Title == title).ToList();
            return (found[0].CalendarId, found.Count);
        }
    }

    [Fact]
    public async Task A_new_password_brings_a_refused_source_back()
    {
        var (other, password) = ($"{Guid.NewGuid():N}@elsewhere.test", "first");
        await CalendarSamples.CreateCalendarAsync(other, "home");
        await using var guarded = await WebServer.StartGuardedCalendarsAsync(() => password);
        using var client = await OpenAsync(server);
        var source = await AddAsync(client, Server(client, guarded.Address, other) with { Password = "first" });
        await client.SynchronizeAsync();
        var home = Assert.Single((await ListAsync(client)).Items, item => item.SourceId == source.Id);

        password = "second";
        await SynchronizeSourcesAsync(client);
        Assert.Equal(ProblemCodes.CredentialsRefused, Assert.Single((await ListAsync(client)).Sources).Problem);

        // Many servers lock out whoever tries again and again.
        var visits = guarded.Requests.Count;
        await SynchronizeSourcesAsync(client);
        Assert.Equal(visits, guarded.Requests.Count);

        using (var refused = await client.SendAsync("PATCH", $"calendar-sources/{source.Id}", new(Password: "third"), Contract.CalendarSourceChangeRequest))
        {
            await refused.AssertProblemAsync(422, ProblemCodes.CredentialsRefused);
        }

        var changed = await client.SendAsync("PATCH", $"calendar-sources/{source.Id}", new(Password: "second"), Contract.CalendarSourceChangeRequest, Contract.CalendarSourceSummary);
        Assert.Equal((other, null), (changed.UserName, changed.Problem));
        await client.SynchronizeAsync();
        var list = await ListAsync(client);
        Assert.Equal(home.Id, Assert.Single(list.Items, item => item.SourceId == source.Id).Id);
        Assert.Null(Assert.Single(list.Sources).Problem);

        // An attempt with the old password can end after the new one was stored. What it says is of no interest any more.
        await server.Services.InScopeAsync(client.User.Scope, async services =>
        {
            var repository = services.GetRequiredService<ICalendarSourceRepository>();
            var stored = Assert.Single(await repository.ListAsync(client.User.Scope, _token));
            var late = stored.State with { Problem = ProblemCodes.CredentialsRefused };
            await repository.SetStateAsync(client.User.Account, source.Id, [1, 2, 3], late, _token);
            Assert.Null(Assert.Single(await repository.ListAsync(client.User.Scope, _token)).State.Problem);
            await repository.SetStateAsync(client.User.Account, source.Id, stored.ProtectedAccess, late, _token);
            Assert.Equal(ProblemCodes.CredentialsRefused, Assert.Single(await repository.ListAsync(client.User.Scope, _token)).State.Problem);
        });
    }

    [Fact]
    public async Task An_invitation_is_answered_in_the_own_calendar_although_a_copy_is_elsewhere()
    {
        var other = $"{Guid.NewGuid():N}@elsewhere.test";
        await CalendarSamples.CreateCalendarAsync(other, "home");
        using var client = await OpenAsync(server);
        var me = client.User.Address;
        await DavServer.Current.PutAsync(other, $"{other}/home/copy.ics", CalendarSamples.Event("shared-uid", "Budget", lines: ["ORGANIZER:mailto:ben@example.org", $"ATTENDEE;PARTSTAT=NEEDS-ACTION:mailto:{me}"]));
        await AddAsync(client, Server(client, DavServer.Current.BaseUrl, other));
        await client.SynchronizeAsync();
        var home = Assert.Single((await ListAsync(client)).Items, item => item.Name == "home");
        var copy = Assert.Single((await client.QueryAsync(Start, End)).Items);
        Assert.Equal((home.Id, false, false), (copy.CalendarId, copy.CanEdit, copy.CanRespond));
        using (var refused = await client.SendAsync("POST", $"events/{copy.EventId}/actions/respond", new("accepted", "UTC"), Contract.EventAnswerRequest))
        {
            await refused.AssertProblemAsync(422, ProblemCodes.UnsupportedByAccount);
        }

        await client.User.DeliverAsync(server, "INBOX", Invitations.Letter("REQUEST", me, "shared-uid", "Budget"));
        var message = await server.Services.InScopeAsync(client.User.Scope, services => services.GetRequiredService<CowlookDbContext>().Messages.AsNoTracking().Select(row => row.Id).SingleAsync(_token));
        Assert.Equal("new", (await client.GetAsync($"messages/{message}/invitation?zone=UTC", Contract.InvitationCard)).State);
        using (var refused = await client.SendAsync("POST", $"messages/{message}/invitation/actions/respond", new("accepted", "UTC", home.Id), Contract.InvitationAnswerRequest))
        {
            await refused.AssertProblemAsync(422, ProblemCodes.UnsupportedByAccount);
        }

        // Even if new events usually go elsewhere.
        await client.SendAsync("PATCH", $"calendars/{home.Id}", new(IsDefault: true), Contract.CalendarChangeRequest, Contract.CalendarSummary);
        var answered = await client.SendAsync("POST", $"messages/{message}/invitation/actions/respond", new("accepted", "UTC"), Contract.InvitationAnswerRequest, Contract.InvitationCard);
        Assert.Equal(client.Calendar.Id, answered.CalendarId);
    }

    [Fact]
    public async Task The_client_adds_a_source_and_says_what_is_wrong_with_it()
    {
        await using var web = await WebServer.StartAsync(http => http.Response.WriteAsync(http.Request.Path == "/a.ics" ? Feed("Club", Entry("a", "Meeting")) : "Hello"));
        using var user = await OpenAsync(server);
        using var tab = new Tab(user.User.OpenBrowser(server, withApiHeaders: false));
        await tab.Session.LoadAsync();
        await tab.Calendar.OpenAsync();
        Assert.Equal(ProblemCodes.NoCalendar, await tab.Calendar.AddSourceAsync(Guid.CreateVersion7(), "web", new Uri(web.Address, "page").AbsoluteUri, null, null, null));
        Assert.Equal(ProblemCodes.ValidationFailed, await tab.Calendar.AddSourceAsync(Guid.CreateVersion7(), "web", "mailto:ann@example.org", null, null, null));
        Assert.Empty(tab.Calendar.Sources);
        Assert.Null(await tab.Calendar.AddSourceAsync(Guid.CreateVersion7(), "web", new Uri(web.Address, "a.ics").AbsoluteUri, "My club", null, null));
        var source = Assert.Single(tab.Calendar.Sources);
        Assert.Equal(source.Id, Assert.Single(tab.Calendar.Calendars, calendar => calendar.Name == "My club").SourceId);
        Assert.Null(await tab.Calendar.ChangeSourceAsync(source.Id, new(Address: new Uri(web.Address, "a.ics").AbsoluteUri)));
        Assert.True(await tab.Calendar.RemoveSourceAsync(source.Id));
        Assert.Equal((0, 1), (tab.Calendar.Sources.Count, tab.Calendar.Calendars.Count));
        await tab.Calendar.SynchroniseAsync();
        Assert.Equal((0, 1), (tab.Calendar.Sources.Count, tab.Calendar.Calendars.Count));
    }

    [Fact]
    public async Task Holidays_come_from_cowlook_itself()
    {
        using var client = await OpenAsync(server);
        var request = new CalendarSourceCreateRequest(Guid.CreateVersion7(), client.User.Account.AccountId.Value, "holidays", "de-by", "Feiertage: Bayern", Language: "de");
        Assert.Equal(("holidays", "Feiertage: Bayern", "de-by", null), await AddAsync(client, request) is var source ? (source.Kind, source.Name, source.Host, source.Problem) : default);
        await client.SynchronizeAsync();
        var calendar = Assert.Single((await ListAsync(client)).Items, item => item.SourceId == request.Id);
        Assert.Equal(("subscription", false, false), (calendar.Kind, calendar.CanWrite, calendar.RemindersEnabled));
        var days = (await client.QueryAsync(Start, End)).Items;
        Assert.Equal(["Heilige Drei Könige", "Neujahr"], days.Select(item => item.Title).Order(StringComparer.Ordinal));
        Assert.All(days, day => Assert.Equal((true, "free"), (day.IsAllDay, day.ShowAs)));

        using (var unknown = await client.SendAsync("POST", "calendar-sources", request with { Id = Guid.CreateVersion7(), Address = "xx" }, Contract.CalendarSourceCreateRequest))
        {
            await unknown.AssertProblemAsync(400, ProblemCodes.ValidationFailed);
        }

        using (var changed = await client.SendAsync("PATCH", $"calendar-sources/{request.Id}", new(Address: "at"), Contract.CalendarSourceChangeRequest))
        {
            await changed.AssertProblemAsync(400, ProblemCodes.ValidationFailed);
        }

        await client.DeleteAsync($"calendar-sources/{request.Id}");
        Assert.Empty((await client.QueryAsync(Start, End)).Items);
    }

    [Fact]
    public async Task Birthdays_follow_the_address_book()
    {
        using var client = await OpenAsync(server);
        var ann = await AddPersonAsync("Ann", "Pier", new(1, 9, 1980));
        await AddPersonAsync("Leap", "Year", new(2, 29));
        await AddPersonAsync("No", "Date", null);
        await AddAsync(client, new(Guid.CreateVersion7(), client.User.Account.AccountId.Value, "birthdays", "birthdays", "Birthdays"));
        await client.SynchronizeAsync();
        Assert.Equal([("Ann Pier’s birthday (1980)", "2027-01-09"), ("Leap Year’s birthday", "2027-02-28")], await ListAsync("2027-03-10T00:00:00Z"));
        Assert.Equal(("Leap Year’s birthday", "2028-02-29"), (await ListAsync("2028-03-10T00:00:00Z"))[^1]);

        await client.DeleteAsync($"contacts/{ann.Summary.ContactId}");
        await AddPersonAsync("Ben", "Quay", new(3, 1));
        await SynchronizeSourcesAsync(client);
        Assert.Equal([("Leap Year’s birthday", "2027-02-28"), ("Ben Quay’s birthday", "2027-03-01")], await ListAsync("2027-03-10T00:00:00Z"));

        async Task<ContactDetail> AddPersonAsync(string given, string family, ContactBirthday? birthday) => await client.SendAsync("POST", "contacts",
            new(Guid.CreateVersion7(), null, new(new(given, family), Birthday: birthday)), Contract.ContactCreateRequest, Contract.ContactDetail);

        async Task<IReadOnlyList<(string, string)>> ListAsync(string end) => [.. (await client.QueryAsync($"{end[..4]}-01-01T00:00:00Z", end)).Items
            .OrderBy(item => item.DisplayStart, StringComparer.Ordinal).Select(item => (item.Title, item.DisplayStart[..10]))];
    }

    [Fact]
    public async Task Nobody_adds_or_changes_sources_of_somebody_else()
    {
        await using var web = await WebServer.StartAsync(http => http.Response.WriteAsync(Feed("Private", Entry("a", "Private"))));
        using var ann = await OpenAsync(server);
        using var ben = await OpenAsync(server);
        var source = await AddAsync(ann, Web(ann, web, "a.ics"));
        using (var refused = await ben.SendAsync("POST", "calendar-sources", Web(ann, web, "a.ics"), Contract.CalendarSourceCreateRequest))
        {
            await refused.AssertProblemAsync(404, ProblemCodes.NotFound);
        }

        using (var refused = await ben.SendAsync("PATCH", $"calendar-sources/{source.Id}", new(Address: web.Address.AbsoluteUri), Contract.CalendarSourceChangeRequest))
        {
            await refused.AssertProblemAsync(404, ProblemCodes.NotFound);
        }

        using (var refused = await ben.Browser.DeleteAsync($"api/v1/calendar-sources/{source.Id}", _token))
        {
            await refused.AssertProblemAsync(404, ProblemCodes.NotFound);
        }

        Assert.Single((await ListAsync(ann)).Sources);
    }

    private static CalendarSourceCreateRequest Web(GroupwareClient client, WebServer web, string path) => new(Guid.CreateVersion7(), client.Calendar.AccountId, "web", new Uri(web.Address, path).AbsoluteUri);

    private static CalendarSourceCreateRequest Server(GroupwareClient client, Uri address, string user) =>
        new(Guid.CreateVersion7(), client.Calendar.AccountId, "server", address.AbsoluteUri, null, user, "any");

    private static string Feed(string name, params string[] entries) => $"BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:-//Web//EN\r\nX-WR-CALNAME:{name}\r\nMETHOD:PUBLISH\r\n{string.Concat(entries)}END:VCALENDAR\r\n";

    private static string Entry(string uid, string title, string more = "") =>
        $"BEGIN:VEVENT\nUID:{uid}\nDTSTAMP:20261201T080000Z\nDTSTART:20270104T090000Z\nDTEND:20270104T100000Z\nSUMMARY:{title}\n{(more.Length == 0 ? "" : more + "\n")}END:VEVENT\n".ReplaceLineEndings("\r\n");

    private static Task<CalendarSourceSummary> AddAsync(GroupwareClient client, CalendarSourceCreateRequest request) =>
        client.SendAsync("POST", "calendar-sources", request, Contract.CalendarSourceCreateRequest, Contract.CalendarSourceSummary);

    private static Task<CalendarListResponse> ListAsync(GroupwareClient client) => client.GetAsync("calendars", Contract.CalendarListResponse);

    /// <summary>As if hours had gone by.</summary>
    private async Task SynchronizeSourcesAsync(GroupwareClient client)
    {
        await server.Services.InScopeAsync(client.User.Scope, services =>
            services.GetRequiredService<ICalendarSourceRepository>().MakeDueAsync(client.User.Scope, DateTimeOffset.MaxValue, DateTimeOffset.UtcNow, _token));
        await client.SynchronizeAsync();
    }
}
