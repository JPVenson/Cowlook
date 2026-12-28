using System.Text;
using Cowlook.Contracts;
using Xunit;
using static Cowlook.Integration.Tests.GroupwareClient;

namespace Cowlook.Integration.Tests;

/// <summary>The events of a calendar file in a calendar of the person.</summary>
public sealed class CalendarImportTests(CowlookServer server)
{
    private const string Start = "2027-01-01T00:00:00Z";
    private const string End = "2027-02-01T00:00:00Z";

    private static readonly CowlookJsonContext Contract = CowlookJsonContext.Default;
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Every_event_of_a_file_is_there_once_however_often_it_is_sent()
    {
        using var client = await OpenAsync(server);
        var file = File(
            Entry("single", "Dentist", "DTSTART:20270104T090000Z\nDTEND:20270104T100000Z\nBEGIN:VALARM\nACTION:EMAIL\nTRIGGER:-PT15M\nATTENDEE:mailto:a@example.org\nSUMMARY:x\nDESCRIPTION:x\nEND:VALARM"),
            Entry("series", "Swimming", "DTSTART:20270105T170000Z\nDTEND:20270105T180000Z\nRRULE:FREQ=WEEKLY;COUNT=3"),
            Entry("series", "Swimming, later", "RECURRENCE-ID:20270112T170000Z\nDTSTART:20270112T190000Z\nDTEND:20270112T200000Z"),
            Entry("local", "Breakfast", "DTSTART:20270106T080000\nDTEND:20270106T083000"),
            Entry("day", "Holiday", "DTSTART;VALUE=DATE:20270107\nDTEND;VALUE=DATE:20270108"),
            "BEGIN:VTODO\r\nUID:task\r\nSUMMARY:No event\r\nEND:VTODO\r\n");
        Assert.Equal(new(4, 4, 0, 0, null), await ImportAsync(client, file));
        var rows = (await client.QueryAsync(Start, End)).Items;
        Assert.Equal(["Dentist 2027-01-04T10:00:00", "Swimming 2027-01-05T18:00:00", "Breakfast 2027-01-06T08:00:00", "Holiday 2027-01-07T00:00:00", "Swimming, later 2027-01-12T20:00:00", "Swimming 2027-01-19T18:00:00"],
            rows.Select(row => $"{row.Title} {row.DisplayStart}"));

        Assert.All(rows, row => Assert.True(row.CanEdit));

        // Somebody has given an event another name since. That stays.
        await client.ChangeEventAsync(rows[0].EventId, new(new() { Title = "Dentist, second floor" }, "Europe/Berlin"));
        Assert.Equal(new(4, 0, 4, 0, null), await ImportAsync(client, file));
        await client.SynchronizeAsync();
        rows = (await client.QueryAsync(Start, End)).Items;
        Assert.Equal((6, "Dentist, second floor"), (rows.Count, rows[0].Title));
    }

    [Fact]
    public async Task A_meeting_of_the_person_becomes_a_note_so_that_nobody_gets_mail()
    {
        using var client = await OpenAsync(server);
        var file = File(
            Entry("mine", "My meeting", $"DTSTART:20270104T090000Z\nDTEND:20270104T100000Z\nORGANIZER:mailto:{client.User.Address}\nATTENDEE:mailto:ann@example.org"),
            Entry("invited", "Her meeting", $"DTSTART:20270105T090000Z\nDTEND:20270105T100000Z\nORGANIZER:mailto:ann@example.org\nATTENDEE:MAILTO:{client.User.Address.ToUpperInvariant()}"),
            Entry("others", "Their meeting", "DTSTART:20270106T090000Z\nDTEND:20270106T100000Z\nORGANIZER:mailto:ann@example.org\nATTENDEE:mailto:ben@example.org"));
        Assert.Equal(3, (await ImportAsync(client, file)).Created);
        Assert.Equal([("My meeting", false), ("Her meeting", false), ("Their meeting", true)], (await client.QueryAsync(Start, End)).Items.Select(row => (row.Title, row.HasAttendees)));
    }

    [Fact]
    public async Task What_makes_no_sense_is_counted_and_the_rest_is_taken()
    {
        using var client = await OpenAsync(server);
        var answer = await ImportAsync(client, File(Entry("bad", "No time", "LOCATION:nowhere"), Entry("good", "Good", "DTSTART:20270104T090000Z\nDTEND:20270104T100000Z")));
        Assert.Equal((2, 2, 0), (answer.Total, answer.Created + answer.Failed, answer.Existing));
        Assert.Contains((await client.QueryAsync(Start, End)).Items, row => row.Title == "Good");
    }

    [Theory]
    [InlineData("<html>Sign in</html>", ProblemCodes.NoCalendar)]
    [InlineData("", ProblemCodes.NoCalendar)]
    public async Task A_file_that_is_no_calendar_is_refused(string content, string code)
    {
        using var client = await OpenAsync(server);
        using var response = await PostAsync(client, content);
        await response.AssertProblemAsync(422, code);
    }

    [Fact]
    public async Task A_file_that_is_too_large_is_refused_before_it_is_read()
    {
        using var client = await OpenAsync(server);
        using var response = await PostAsync(client, new string('x', 11 * 1024 * 1024));
        await response.AssertProblemAsync(422, ProblemCodes.LimitExceeded);
    }

    [Fact]
    public async Task A_calendar_from_the_web_takes_no_file()
    {
        await using var web = await WebServer.StartAsync(http => http.Response.Body.WriteAsync(Encoding.UTF8.GetBytes(File(Entry("a", "New Year", "DTSTART:20270101T090000Z\nDTEND:20270101T100000Z")))).AsTask());
        using var client = await OpenAsync(server);
        var added = new CalendarSourceCreateRequest(Guid.CreateVersion7(), client.User.Account.AccountId.Value, "web", web.Address.AbsoluteUri, null, null, null);
        var source = await client.SendAsync("POST", "calendar-sources", added, Contract.CalendarSourceCreateRequest, Contract.CalendarSourceSummary);
        using var response = await PostAsync(client, File(), source.Id);
        await response.AssertProblemAsync(403, ProblemCodes.PermissionDenied);
    }

    private static string File(params string[] entries) => $"BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:-//Other//EN\r\nMETHOD:PUBLISH\r\n{string.Concat(entries)}END:VCALENDAR\r\n";

    private static string Entry(string uid, string title, string more) =>
        $"BEGIN:VEVENT\nUID:{uid}\nDTSTAMP:20261201T080000Z\nSUMMARY:{title}\n{more}\nEND:VEVENT\n".ReplaceLineEndings("\r\n");

    private Task<HttpResponseMessage> PostAsync(GroupwareClient client, string content, Guid? calendar = null) =>
        client.Browser.PostAsync($"api/v1/calendars/{calendar ?? client.Calendar.Id}/actions/import?zone=Europe/Berlin", new StringContent(content, Encoding.UTF8, "text/calendar"), _token);

    private async Task<CalendarImportResponse> ImportAsync(GroupwareClient client, string content)
    {
        using var response = await PostAsync(client, content);
        return await client.ReadAsync(response, Contract.CalendarImportResponse);
    }
}
