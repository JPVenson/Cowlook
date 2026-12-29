using System.Net;
using System.Net.Http.Json;
using Cowlook.Contracts;
using Cowlook.Core.Repositories;
using Cowlook.Persistence;
using Cowlook.Server.Services.Compose;
using Cowlook.Server.Services.Groupware;
using Cowlook.Server.Services.Sync;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static Cowlook.Integration.Tests.GroupwareClient;

namespace Cowlook.Integration.Tests;

/// <summary>Calendars and events from the server through the store to the API, and back (architecture/09, sections 8 and 9).</summary>
public sealed class CalendarTests(CowlookServer server)
{
    private static readonly CowlookJsonContext Contract = CowlookJsonContext.Default;
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_first_visit_brings_a_calendar_and_an_address_book()
    {
        using var client = await OpenAsync(server);
        var answer = await client.GetAsync("calendars", Contract.CalendarListResponse);
        var calendar = Assert.Single(answer.Items);
        Assert.Equal(("Calendar", true, true, true, true, true), (calendar.Name, calendar.IsDefault, calendar.IsDefaultTaskList, calendar.IsVisible, calendar.CanWrite, calendar.IsLoaded));
        Assert.Matches("^#[0-9A-F]{6}$", calendar.Color);

        // Radicale sends no mail, so nobody can be invited.
        Assert.Equal((false, "none", "none"), (calendar.CanInvite, calendar.Scheduling.OrganizerMail, calendar.Scheduling.Replies));
        Assert.Equal((calendar.AccountId, "current", true), (answer.Accounts[0].AccountId, answer.Accounts[0].State, answer.Accounts[0].CanCreateCalendars));
        var book = Assert.Single((await client.GetAsync("address-books", Contract.AddressBookListResponse)).Items);
        Assert.Equal((true, true, true, 0), (book.IsDefault, book.CanWrite, book.IsLoaded, book.ContactCount));
    }

    [Fact]
    public async Task Calendars_are_created_changed_and_deleted_and_choices_stay()
    {
        using var client = await OpenAsync(server);
        var request = new CalendarCreateRequest(Guid.CreateVersion7(), client.Calendar.AccountId, "Work", "#a4262c", HoldsTasks: false);
        var work = await client.SendAsync("POST", "calendars", request, Contract.CalendarCreateRequest, Contract.CalendarSummary);
        Assert.Equal((request.Id, "Work", "#A4262C", true, false, false), (work.Id, work.Name, work.Color, work.HoldsEvents, work.HoldsTasks, work.IsDefault));
        Assert.Equal(work.Id, (await client.SendAsync("POST", "calendars", request, Contract.CalendarCreateRequest, Contract.CalendarSummary)).Id);

        var changed = await ChangeAsync(new(Name: "Job", Color: "#107c10", IsVisible: false, SortOrder: 0.5, RemindersEnabled: false, IsDefault: true));
        Assert.Equal(("Job", "#107C10", false, 0.5, false, true), (changed.Name, changed.Color, changed.IsVisible, changed.SortOrder, changed.RemindersEnabled, changed.IsDefault));
        using (var refused = await client.SendAsync("PATCH", $"calendars/{work.Id}", new(IsDefaultTaskList: true), Contract.CalendarChangeRequest))
        {
            await refused.AssertProblemAsync(422, ProblemCodes.UnsupportedByAccount);
        }

        // Another program sees the new name and colour. A new look at the server keeps the rest.
        await client.SynchronizeAsync();
        var items = (await client.GetAsync("calendars", Contract.CalendarListResponse)).Items;
        Assert.Equal(["Job", "Calendar"], items.Select(item => item.Name));
        Assert.Equal([true, false], items.Select(item => item.IsDefault));

        await client.DeleteAsync($"calendars/{work.Id}");
        var left = Assert.Single((await client.GetAsync("calendars", Contract.CalendarListResponse)).Items);
        Assert.Equal((client.Calendar.Id, true), (left.Id, left.IsDefault));

        Task<CalendarSummary> ChangeAsync(CalendarChangeRequest change) =>
            client.SendAsync("PATCH", $"calendars/{work.Id}", change, Contract.CalendarChangeRequest, Contract.CalendarSummary);
    }

    [Fact]
    public async Task Whoever_is_faster_than_the_first_look_at_the_server_is_served_all_the_same()
    {
        var users = await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => TestUser.SignInAsync(server)));
        await Task.WhenAll(users.Select(async user =>
        {
            // Nothing is known about the calendars of this person yet, not even who they are there.
            var engine = server.Services.GetRequiredService<GroupwareEngine>();
            engine.Drop(user.Account);
            await server.Services.InScopeAsync(user.Scope, services => services.GetRequiredService<CowlookDbContext>().GroupwareAccounts
                .Where(row => row.AccountId == user.Account.AccountId.Value).ExecuteDeleteAsync(_token));
            using var browser = user.OpenBrowser(server);
            using var response = await browser.PostAsJsonAsync("api/v1/calendars", new(Guid.CreateVersion7(), user.Account.AccountId.Value, "Quick"), Contract.CalendarCreateRequest, _token);
            Assert.True(response.IsSuccessStatusCode, $"{response.StatusCode} {await response.Content.ReadAsStringAsync(_token)}");
        }));
    }

    [Fact]
    public async Task Calendars_that_come_and_go_during_a_synchronisation_stay_as_they_were_left()
    {
        using var client = await OpenAsync(server);
        using var stop = new CancellationTokenSource();
        var passes = Task.Run(async () =>
        {
            while (!stop.IsCancellationRequested)
            {
                await client.SynchronizeAsync();
            }
        }, _token);
        for (var number = 0; number < 8; number++)
        {
            var id = Guid.CreateVersion7();
            var created = await client.SendAsync("POST", "calendars", new(id, client.Calendar.AccountId, $"Number {number}"), Contract.CalendarCreateRequest, Contract.CalendarSummary);
            Assert.Equal(id, created.Id);
            Assert.Contains((await client.GetAsync("calendars", Contract.CalendarListResponse)).Items, item => item.Id == id);
            await client.DeleteAsync($"calendars/{id}");
            Assert.DoesNotContain((await client.GetAsync("calendars", Contract.CalendarListResponse)).Items, item => item.Id == id);
        }

        await stop.CancelAsync();
        await passes;
        Assert.Equal(client.Calendar.Id, Assert.Single((await client.GetAsync("calendars", Contract.CalendarListResponse)).Items).Id);
    }

    [Fact]
    public async Task Links_categories_and_the_online_meeting_are_kept_and_go_along_when_an_event_is_forwarded()
    {
        using var client = await OpenAsync(server);
        Assert.True(client.Calendar.CanLink);
        var created = await client.CreateEventAsync(new(At("2027-01-04T10:00:00"), At("2027-01-04T11:00:00"), "Review", "Room 2", Categories: ["Travel"], Classification: "private",
            Reminders: [new(MinutesBefore: 15)], JoinUrl: "https://meet.example.org/abc", Links: [new("https://example.org/plan", "The plan")]));
        Assert.Equal(("https://meet.example.org/abc", "Travel"), (created.Summary.JoinUrl, Assert.Single(created.Summary.Categories)));
        Assert.Equal(("The plan", "https://example.org/plan"), Assert.Single(created.Attachments) is var link ? (link.Name, link.Link) : default);
        var id = created.Summary.EventId;
        foreach (var wrong in new EventPatch[] { new(JoinUrl: "javascript:alert(1)"), new(Links: [new("file:///etc/passwd")]) })
        {
            using var refused = await client.SendAsync("PATCH", $"events/{id}", new(wrong, "Europe/Berlin"), Contract.EventChangeRequest);
            await refused.AssertProblemAsync(400, ProblemCodes.ValidationFailed);
        }

        var draft = await client.SendAsync("POST", "drafts", new("new", Subject: "Review", Text: "See you there", EventId: id), Contract.DraftSeed, Contract.Draft);
        var file = Assert.Single(draft.Attachments);
        Assert.Equal(("Review.ics", "text/calendar"), (file.Name, file.MediaType));
        var text = await server.Services.InScopeAsync(client.User.Scope, async services =>
        {
            await using var content = (await services.GetRequiredService<IDraftService>().OpenFileAsync(client.User.Scope, draft.Id, file.Id, _token)).Content;
            return await new StreamReader(content).ReadToEndAsync(_token);
        });
        Assert.Contains("SUMMARY:Review", text, StringComparison.Ordinal);
        Assert.Contains("CONFERENCE", text, StringComparison.Ordinal);
        Assert.DoesNotContain("VALARM", text, StringComparison.Ordinal);
        Assert.DoesNotContain("PRIVATE", text, StringComparison.Ordinal);

        var changed = await client.ChangeEventAsync(id, new(new(Categories: [], JoinUrl: "", Links: []), "Europe/Berlin"));
        Assert.Equal((null, 0, 0), (changed.Event.Summary.JoinUrl, changed.Event.Attachments.Count, changed.Event.Summary.Categories.Count));
    }

    [Fact]
    public async Task A_file_inside_of_an_event_can_be_saved_by_its_owner_only()
    {
        using var client = await OpenAsync(server);
        using var other = await OpenAsync(server);
        const string text = "BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:-//Phone//EN\r\nBEGIN:VEVENT\r\nUID:with-file\r\nDTSTAMP:20261201T080000Z\r\nDTSTART:20270104T090000Z\r\nDTEND:20270104T100000Z\r\nSUMMARY:With a file\r\n"
            + "ATTACH;FMTTYPE=text/html;ENCODING=BASE64;VALUE=BINARY;FILENAME=notes.html:PGI+SGVsbG88L2I+\r\nEND:VEVENT\r\nEND:VCALENDAR\r\n";
        await DavServer.Current.PutAsync(client.User.Address, $"{await client.FindCalendarPathAsync()}with-file.ics", text);
        await client.SynchronizeAsync();
        var row = Assert.Single((await client.QueryAsync("2027-01-04T00:00:00Z", "2027-01-05T00:00:00Z")).Items);
        var detail = await client.GetAsync($"events/{row.EventId}?zone=UTC", Contract.EventDetail);
        var file = Assert.Single(detail.Attachments);
        using var saved = await client.Browser.GetAsync($"api/v1/events/{row.EventId}/files/{file.FileId}", _token);
        Assert.Equal(("application/octet-stream", "<b>Hello</b>"), (saved.Content.Headers.ContentType!.MediaType, await saved.Content.ReadAsStringAsync(_token)));
        Assert.Contains("notes.html", saved.Content.Headers.ContentDisposition!.ToString(), StringComparison.Ordinal);
        using var refused = await other.Browser.GetAsync($"api/v1/events/{row.EventId}/files/{file.FileId}", _token);
        Assert.Equal(HttpStatusCode.NotFound, refused.StatusCode);
    }

    [Fact]
    public async Task An_event_is_stored_at_the_server_first_and_comes_back_as_it_is_there()
    {
        using var client = await OpenAsync(server);
        var created = await client.CreateEventAsync(new(At("2027-01-04T10:00:00"), At("2027-01-04T11:30:00"), "Review", "Room 2", "All of it", Reminders: [new(MinutesBefore: 15), new(At: new(2027, 1, 3, 8, 0, 0, TimeSpan.Zero))]));
        var row = created.Summary;
        Assert.Equal(("single", "Review", "Room 2", "2027-01-04T10:00:00", "2027-01-04T11:30:00", "busy", true, false, true),
            (row.Kind, row.Title, row.Location, row.DisplayStart, row.DisplayEnd, row.ShowAs, row.CanEdit, row.CanRespond, row.HasReminder));
        Assert.Equal(("zoned", "2027-01-04T10:00:00", "Europe/Berlin", new DateTimeOffset(2027, 1, 4, 9, 0, 0, TimeSpan.Zero)), (row.Start.Kind, row.Start.Local, row.Start.Zone, row.Start.Utc));
        Assert.Equal("All of it", created.Description);
        Assert.Equal([15, null], created.Reminders.Select(reminder => reminder.MinutesBefore));
        Assert.Equal(new DateTimeOffset(2027, 1, 3, 8, 0, 0, TimeSpan.Zero), created.Reminders[1].At);
        Assert.Contains("SUMMARY:Review", await client.ReadRawAsync(row.EventId));

        // Somebody in another zone sees the same instant at another time of day.
        var window = await client.QueryAsync("2027-01-04T00:00:00Z", "2027-01-05T00:00:00Z", "America/New_York");
        Assert.Equal("2027-01-04T04:00:00", Assert.Single(window.Items).DisplayStart);
        Assert.Empty((await client.QueryAsync("2027-01-04T10:30:00Z", "2027-01-05T00:00:00Z")).Items);

        var changed = await client.ChangeEventAsync(row.EventId, new(new(Title: "Second review", Location: "", Reminders: [new(created.Reminders[0].Key)]), "Europe/Berlin"), row.Etag);
        Assert.Equal(("Second review", null, "2027-01-04T10:00:00"), (changed.Event.Summary.Title, changed.Event.Summary.Location, changed.Event.Summary.DisplayStart));
        Assert.Equal(created.Reminders[0], Assert.Single(changed.Event.Reminders));
        Assert.NotEqual(row.Etag, changed.Event.Summary.Etag);

        using (var stale = await client.SendAsync("PATCH", $"events/{row.EventId}", new(new(Title: "Third"), "Europe/Berlin"), Contract.EventChangeRequest, row.Etag))
        {
            var problem = await stale.AssertProblemAsync(412, ProblemCodes.StateMismatch);
            Assert.Equal((changed.Event.Summary.Etag, "Second review"), (problem.CurrentEtag, problem.Current!.Event!.Summary.Title));
        }

        await client.DeleteAsync($"events/{row.EventId}");
        Assert.Null(await client.ReadRawAsync(row.EventId));
        Assert.Empty((await client.QueryAsync("2027-01-01T00:00:00Z", "2027-02-01T00:00:00Z")).Items);
    }

    [Fact]
    public async Task Whole_days_stay_on_their_days_in_every_zone()
    {
        using var client = await OpenAsync(server);
        await client.CreateEventAsync(new(Day(2027, 1, 5), Day(2027, 1, 7), "Trip"));
        foreach (var (zone, start, end) in new[]
        {
            ("Pacific/Auckland", "2027-01-04T11:00:00Z", "2027-01-05T11:00:00Z"), ("America/Los_Angeles", "2027-01-05T08:00:00Z", "2027-01-06T08:00:00Z")
        })
        {
            var row = Assert.Single((await client.QueryAsync(start, end, zone)).Items);
            Assert.Equal((true, "2027-01-05T00:00:00", "2027-01-07T00:00:00", "free"), (row.IsAllDay, row.DisplayStart, row.DisplayEnd, row.ShowAs));
        }

        // The day before begins and ends without it, in the far east as well as in the far west.
        Assert.Empty((await client.QueryAsync("2027-01-03T11:00:00Z", "2027-01-04T11:00:00Z", "Pacific/Auckland")).Items);
        Assert.Empty((await client.QueryAsync("2027-01-04T08:00:00Z", "2027-01-05T08:00:00Z", "America/Los_Angeles")).Items);
        using var refused = await client.SendAsync("POST", "events", new(Guid.CreateVersion7(), client.Calendar.Id, new(Day(2027, 1, 5), Day(2027, 1, 5)), "UTC"), Contract.EventCreateRequest);
        Assert.Equal(["/event/end"], (await refused.AssertProblemAsync(400, ProblemCodes.ValidationFailed)).Pointers());
    }

    [Fact]
    public async Task A_series_is_changed_for_one_occurrence_for_all_following_and_as_a_whole()
    {
        using var client = await OpenAsync(server);
        var created = await client.CreateEventAsync(new(At("2027-03-01T09:00:00"), At("2027-03-01T10:00:00"), "Weekly",
            Recurrence: new(new("weekly", DaysOfWeek: ["monday"], FirstDayOfWeek: "monday"), Count: 8)));
        var id = created.Summary.EventId;
        Assert.Equal(("series", "weekly", 8, 0), (created.Summary.Kind, created.Recurrence!.Pattern!.Type, created.Recurrence.Count, created.ExceptionCount));

        // The clock changes on 28 March. The meeting stays at nine o'clock.
        var rows = (await QueryAsync()).ToList();
        Assert.Equal(8, rows.Count);
        Assert.All(rows, row => Assert.EndsWith("T09:00:00", row.DisplayStart, StringComparison.Ordinal));
        Assert.Equal("20270329T070000Z", rows[4].OccurrenceKey);

        var one = await client.ChangeEventAsync(id, new(new(At("2027-03-08T14:00:00"), At("2027-03-08T15:00:00"), "Moved"), "Europe/Berlin", "this", rows[1].OccurrenceKey));
        Assert.Equal(("exception", rows[1].OccurrenceKey, "Moved", "2027-03-08T14:00:00"), (one.Event.Summary.Kind, one.Event.Summary.OccurrenceKey, one.Event.Summary.Title, one.Event.Summary.DisplayStart));
        await client.DeleteAsync($"events/{id}?scope=this&occurrenceKey={rows[2].OccurrenceKey}");
        rows = [.. await QueryAsync()];
        Assert.Equal(["2027-03-01T09:00:00", "2027-03-08T14:00:00", "2027-03-22T09:00:00"], rows.Take(3).Select(row => row.DisplayStart));

        // A new time for all orphans both. The person has to decide.
        var later = new EventPatch(At("2027-03-01T11:00:00"), At("2027-03-01T12:00:00"));
        using (var refused = await client.SendAsync("PATCH", $"events/{id}", new(later, "Europe/Berlin"), Contract.EventChangeRequest))
        {
            Assert.Equal(2, (await refused.AssertProblemAsync(409, ProblemCodes.ExceptionsAffected)).Count);
        }

        await client.ChangeEventAsync(id, new(later, "Europe/Berlin", Exceptions: "shift"));
        rows = [.. await QueryAsync()];
        Assert.Equal(["2027-03-01T11:00:00", "2027-03-08T16:00:00", "2027-03-22T11:00:00"], rows.Take(3).Select(row => row.DisplayStart));

        var newId = Guid.CreateVersion7();
        var change = new EventChangeRequest(new(Title: "New name"), "Europe/Berlin", "following", rows[4].OccurrenceKey, newId);
        var split = await client.ChangeEventAsync(id, change);
        Assert.Equal((id, newId, "New name"), (split.Event.Summary.EventId, split.Following!.Summary.EventId, split.Following.Summary.Title));
        rows = [.. await QueryAsync()];
        Assert.Equal(["Weekly", "Moved", "Weekly", "Weekly", "New name", "New name", "New name"], rows.Select(row => row.Title));

        // Once more after a lost answer.
        Assert.Equal(newId, (await client.ChangeEventAsync(id, change)).Following!.Summary.EventId);
        Assert.Equal(7, (await QueryAsync()).Count);

        // The id of something else, or of the series itself, must never shorten the series.
        var other = (await client.CreateEventAsync(new(GroupwareClient.Day(2027, 9, 1), GroupwareClient.Day(2027, 9, 2), "Other"))).Summary.EventId;
        var before = await client.ReadRawAsync(id);
        var first = (await QueryAsync()).First(row => row.EventId == id && row.Title == "Weekly" && row.Kind == "occurrence" && row.DisplayStart != "2027-03-01T11:00:00");
        foreach (var wrong in new[] { other, id })
        {
            using var refused = await client.SendAsync("PATCH", $"events/{id}", change with { OccurrenceKey = first.OccurrenceKey, NewEventId = wrong }, Contract.EventChangeRequest);
            await refused.AssertProblemAsync(409, ProblemCodes.AlreadyExists);
        }

        Assert.Equal(before, await client.ReadRawAsync(id));

        // The server stopped between the two writes, so the old series has its old length. The repeated request finishes the work.
        var path = $"{await client.FindCalendarPathAsync()}{id}.ics";
        var shortened = (await DavServer.Current.GetAsync(client.User.Address, path))!;
        Assert.Contains("COUNT=5", shortened, StringComparison.Ordinal);
        await DavServer.Current.PutAsync(client.User.Address, path, shortened.Replace("COUNT=5", "COUNT=8", StringComparison.Ordinal));
        await client.SynchronizeAsync();
        Assert.Equal(10, (await QueryAsync()).Count);
        await client.ChangeEventAsync(id, change);
        Assert.Equal(7, (await QueryAsync()).Count);

        await client.DeleteAsync($"events/{newId}?scope=following&occurrenceKey={rows[5].OccurrenceKey}");
        Assert.Equal(5, (await QueryAsync()).Count);
        await client.DeleteAsync($"events/{id}");
        Assert.Equal("New name", Assert.Single(await QueryAsync()).Title);

        async Task<IReadOnlyList<EventSummary>> QueryAsync() => (await client.QueryAsync("2027-02-01T00:00:00Z", "2027-06-01T00:00:00Z")).Items;
    }

    [Fact]
    public async Task A_series_that_was_divided_by_half_is_put_in_order_by_itself()
    {
        using var client = await OpenAsync(server);
        var id = (await client.CreateEventAsync(new(At("2027-03-01T09:00:00"), At("2027-03-01T10:00:00"), "Weekly", Recurrence: new(new("weekly", DaysOfWeek: ["monday"], FirstDayOfWeek: "monday"), Count: 8)))).Summary.EventId;
        var (key, newId) = ((await QueryAsync())[5].OccurrenceKey!, Guid.CreateVersion7());

        // The server stopped before the first write: there is no new series, and the old one keeps all its appointments.
        await NoteAsync();
        await client.SynchronizeAsync();
        Assert.Equal((8, 0), ((await QueryAsync()).Count, await CountNotesAsync()));

        await client.ChangeEventAsync(id, new(new(Title: "New name"), "Europe/Berlin", "following", key, newId));
        Assert.Equal((8, 0), ((await QueryAsync()).Count, await CountNotesAsync()));

        // It stopped before the second write: the old series has its old length beside the new one.
        var path = $"{await client.FindCalendarPathAsync()}{id}.ics";
        await DavServer.Current.PutAsync(client.User.Address, path, (await DavServer.Current.GetAsync(client.User.Address, path))!.Replace("COUNT=5", "COUNT=8", StringComparison.Ordinal));
        await client.SynchronizeAsync();
        Assert.Equal(11, (await QueryAsync()).Count);
        for (var count = 0; count < 2; count++)
        {
            // The second time only the note was left behind.
            await NoteAsync();
            await client.SynchronizeAsync();
            Assert.Equal(["Weekly", "Weekly", "Weekly", "Weekly", "Weekly", "New name", "New name", "New name"], (await QueryAsync()).Select(row => row.Title));
            Assert.Equal(0, await CountNotesAsync());
        }

        async Task<IReadOnlyList<EventSummary>> QueryAsync() => (await client.QueryAsync("2027-02-01T00:00:00Z", "2027-06-01T00:00:00Z")).Items;

        Task NoteAsync() => server.Services.InScopeAsync(client.User.Scope, services =>
            services.GetRequiredService<ICalendarItemRepository>().NoteSplitAsync(client.User.Account, new(new(id), key, newId), _token));

        Task<int> CountNotesAsync() => server.Services.InScopeAsync(client.User.Scope, async services =>
            (await services.GetRequiredService<ICalendarItemRepository>().ListSplitsAsync(client.User.Account, _token)).Count);
    }

    [Fact]
    public async Task Series_are_found_far_outside_of_the_stored_period()
    {
        using var client = await OpenAsync(server);
        await client.CreateEventAsync(new(Day(2010, 5, 1), Day(2010, 5, 2), "Birthday", Recurrence: new(new("yearlyOnDate", Month: 5, DayOfMonth: 1))));
        await client.CreateEventAsync(new(Day(2040, 5, 1), Day(2040, 5, 2), "Once"));
        foreach (var year in new[] { 2011, 2027, 2040 })
        {
            var rows = (await client.QueryAsync($"{year}-04-15T00:00:00Z", $"{year}-05-15T00:00:00Z")).Items;
            Assert.Equal(year == 2040 ? ["Birthday", "Once"] : ["Birthday"], rows.Select(row => row.Title).Order(StringComparer.Ordinal));
            Assert.All(rows, row => Assert.Equal($"{year}-05-01T00:00:00", row.DisplayStart));
        }
    }

    [Fact]
    public async Task Changes_of_another_program_arrive_and_are_announced()
    {
        using var client = await OpenAsync(server);
        var path = await client.FindCalendarPathAsync();
        var changes = server.Services.GetRequiredService<ChangeHub>().Subscribe(client.User.Scope.PrincipalId, _token);
        await DavServer.Current.PutAsync(client.User.Address, $"{path}phone.ics", CalendarSamples.Event("phone", "From the phone"));
        await client.SynchronizeAsync();
        var row = Assert.Single((await client.QueryAsync("2027-01-01T00:00:00Z", "2027-02-01T00:00:00Z")).Items);
        Assert.Equal("From the phone", row.Title);
        var types = new List<string>();
        while (changes.TryRead(out var notice))
        {
            types.Add(notice.Change!.Type);
            Assert.True(notice.Change.Type != StateTypes.Event || notice.Change.ContainerIds!.Single() == client.Calendar.Id);
        }

        Assert.Equal([StateTypes.Event, StateTypes.Reminder], types.Order(StringComparer.Ordinal));

        // What cowlook does not know stays in the text, and the id stays with the event.
        var changed = await client.ChangeEventAsync(row.EventId, new(new(Title: "Renamed here"), "UTC"));
        Assert.Contains("X-PHONE:keep", await DavServer.Current.GetAsync(client.User.Address, $"{path}phone.ics"));
        await DavServer.Current.DeleteAsync(client.User.Address, $"{path}phone.ics");
        await client.SynchronizeAsync();
        using var gone = await client.Browser.GetAsync($"api/v1/events/{changed.Event.Summary.EventId}?zone=UTC", _token);
        await gone.AssertProblemAsync(404, ProblemCodes.NotFound);
    }

    [Fact]
    public async Task A_change_meets_one_made_on_a_phone_a_moment_before()
    {
        using var client = await OpenAsync(server);
        var path = await client.FindCalendarPathAsync();
        await DavServer.Current.PutAsync(client.User.Address, $"{path}phone.ics", CalendarSamples.Event("phone", "Title"));
        await client.SynchronizeAsync();
        var row = Assert.Single((await client.QueryAsync("2027-01-01T00:00:00Z", "2027-02-01T00:00:00Z")).Items);

        // Another field: both changes survive, although cowlook has not seen the first one.
        await DavServer.Current.PutAsync(client.User.Address, $"{path}phone.ics", CalendarSamples.Event("phone", "Title", lines: "LOCATION:Phone room"));
        var merged = await client.ChangeEventAsync(row.EventId, new(new(Title: "Cowlook title"), "UTC"), row.Etag);
        Assert.Equal(("Cowlook title", "Phone room"), (merged.Event.Summary.Title, merged.Event.Summary.Location));

        // The same field: nobody is overwritten.
        await DavServer.Current.PutAsync(client.User.Address, $"{path}phone.ics", CalendarSamples.Event("phone", "Phone title"));
        using (var collision = await client.SendAsync("PATCH", $"events/{row.EventId}", new(new(Title: "Cowlook again"), "UTC"), Contract.EventChangeRequest, merged.Event.Summary.Etag))
        {
            Assert.Equal("Phone title", (await collision.AssertProblemAsync(412, ProblemCodes.StateMismatch)).Current!.Event!.Summary.Title);
        }

        await DavServer.Current.DeleteAsync(client.User.Address, $"{path}phone.ics");
        using var gone = await client.SendAsync("PATCH", $"events/{row.EventId}", new(new(Title: "Too late"), "UTC"), Contract.EventChangeRequest);
        await gone.AssertProblemAsync(404, ProblemCodes.NotFound);
        Assert.Empty((await client.QueryAsync("2027-01-01T00:00:00Z", "2027-02-01T00:00:00Z")).Items);
    }

    [Fact]
    public async Task An_event_is_found_by_everything_somebody_remembers_of_it()
    {
        using var client = await OpenAsync(server);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeBySystemTimeZoneId(DateTime.UtcNow, "Europe/Berlin")); // where the search takes place
        await client.CreateEventAsync(Draft(-400, "Müllers Umzug", "Straße am Hafen"));
        await client.CreateEventAsync(Draft(40, "Visit", "Harbour", "Bring the müller contract"));
        var weekly = await client.CreateEventAsync(Draft(-70, "Muller calls", repeats: new(new("daily", Interval: 7))));
        await client.CreateEventAsync(Draft(-20, "Muller training", repeats: new(new("daily"), Count: 3)));
        await client.CreateEventAsync(Draft(3, "Something else"));

        // What is to come, the nearest first, and then what is over, the latest first. A series appears once.
        var found = await SearchAsync("muller");
        Assert.Equal(["Muller calls", "Visit", "Muller training", "Müllers Umzug"], found.Items.Select(item => item.Title));
        Assert.Equal((2, false), (found.UpcomingCount, found.IsTruncated));
        Assert.Equal([In(0), In(40), In(-18), In(-400)], found.Items.Select(item => item.DisplayStart));
        Assert.NotNull(found.Items[0].OccurrenceKey);

        // One occurrence that has another name is found by it, and the series no longer by that date.
        await client.ChangeEventAsync(weekly.Summary.EventId, new(new(Title: "Quarterly review"), "Europe/Berlin", "this", found.Items[0].OccurrenceKey));
        Assert.Equal(In(0), Assert.Single((await SearchAsync("quarterly")).Items).DisplayStart);
        Assert.Equal(In(7), (await SearchAsync("calls")).Items[0].DisplayStart);

        // All words count, wherever they are, and a hidden calendar is searched as well.
        await client.SendAsync("PATCH", $"calendars/{client.Calendar.Id}", new(IsVisible: false), Contract.CalendarChangeRequest, Contract.CalendarSummary);
        Assert.Equal("Müllers Umzug", Assert.Single((await SearchAsync("HAFEN mull strasse")).Items).Title);
        Assert.Empty((await SearchAsync("muller nobody")).Items);
        Assert.Empty((await SearchAsync("%")).Items);
        using var nothing = await client.SendAsync("POST", "events/search", new("  ", "Europe/Berlin"), Contract.EventSearch);
        await nothing.AssertProblemAsync(400, ProblemCodes.ValidationFailed);

        string In(int days) => $"{today.AddDays(days):yyyy-MM-dd}T00:00:00";

        EventTime On(int days) => new("date", Date: today.AddDays(days));

        EventDraft Draft(int days, string title, string? location = null, string? description = null, Recurrence? repeats = null) => new(On(days), On(days + 1), title, location, description, Recurrence: repeats);

        Task<EventSearchResult> SearchAsync(string text) => client.SendAsync("POST", "events/search", new(text, "Europe/Berlin"), Contract.EventSearch, Contract.EventSearchResult);
    }

    [Fact]
    public async Task An_event_moves_to_another_calendar_and_hides_with_it()
    {
        using var client = await OpenAsync(server);
        var other = await client.SendAsync("POST", "calendars", new(Guid.CreateVersion7(), client.Calendar.AccountId, "Other"), Contract.CalendarCreateRequest, Contract.CalendarSummary);
        var created = await client.CreateEventAsync(new(Day(2027, 1, 5), Day(2027, 1, 6), "Wanderer"));
        using (var moved = await client.SendAsync("POST", $"events/{created.Summary.EventId}/actions/move-event", new(other.Id), Contract.ItemMoveRequest))
        {
            Assert.Equal(HttpStatusCode.NoContent, moved.StatusCode);
        }

        await client.SynchronizeAsync();
        var row = Assert.Single((await client.QueryAsync("2027-01-01T00:00:00Z", "2027-02-01T00:00:00Z")).Items);
        Assert.Equal((created.Summary.EventId, other.Id), (row.EventId, row.CalendarId));
        await client.SendAsync("PATCH", $"calendars/{other.Id}", new(IsVisible: false), Contract.CalendarChangeRequest, Contract.CalendarSummary);
        Assert.Empty((await client.QueryAsync("2027-01-01T00:00:00Z", "2027-02-01T00:00:00Z")).Items);
    }

    [Fact]
    public async Task An_unusual_rule_and_a_damaged_entry_do_no_harm()
    {
        using var client = await OpenAsync(server);
        var path = await client.FindCalendarPathAsync();
        await DavServer.Current.PutAsync(client.User.Address, $"{path}odd.ics", CalendarSamples.Event("odd", "Odd", lines: "RRULE:FREQ=MONTHLY;BYDAY=MO,WE;BYSETPOS=2;COUNT=3"));
        await client.SynchronizeAsync();
        var row = (await client.QueryAsync("2027-01-01T00:00:00Z", "2027-12-01T00:00:00Z")).Items[0];
        var detail = await client.GetAsync($"events/{row.EventId}?zone=UTC", Contract.EventDetail);
        Assert.Null(detail.Recurrence!.Pattern);
        Assert.StartsWith("FREQ=MONTHLY", detail.Recurrence.Rule, StringComparison.Ordinal);

        // Everything but the rule can be changed, and the rule stays.
        var changed = await client.ChangeEventAsync(row.EventId, new(new(Title: "Still odd"), "UTC"));
        Assert.Equal(detail.Recurrence.Rule, changed.Event.Recurrence!.Rule);
    }

    [Fact]
    public async Task Nobody_is_invited_where_nobody_sends_the_mail()
    {
        using var client = await OpenAsync(server);
        using var refused = await client.SendAsync("POST", "events", new(Guid.CreateVersion7(), client.Calendar.Id,
            new(Day(2027, 1, 5), Day(2027, 1, 6), Attendees: [new("ben@example.org")]), "UTC"), Contract.EventCreateRequest);
        await refused.AssertProblemAsync(422, ProblemCodes.UnsupportedByAccount);
    }
}
