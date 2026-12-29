using System.Text.Json.Nodes;
using Cowlook.Core.Calendar;
using Cowlook.Providers.Dav;
using Cowlook.Providers.Graph;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Cowlook.Tests;

/// <summary>Events of Microsoft Graph as calendar text and back (architecture/13, 8.6 to 8.9).</summary>
public sealed class GraphEventTests
{
    private const string Me = "me@outlook.example";
    private static readonly ServiceProvider Services = new ServiceCollection().AddCowlookDav([]).BuildServiceProvider();
    private static readonly ICalendarObjectParser Parser = Services.GetRequiredService<ICalendarObjectParser>();
    private static readonly ICalendarObjectEditor Editor = Services.GetRequiredService<ICalendarObjectEditor>();
    private readonly EventReader _reader = new(Me, Services.GetRequiredService<ITimeZoneCatalog>());
    private readonly EventWriter _writer = new(Services.GetRequiredService<ITimeZoneCatalog>());

    /// <summary>From https://learn.microsoft.com/en-us/graph/api/calendar-list-events, shortened.</summary>
    private const string Example = """
        {
          "id": "AAMkADBm=", "createdDateTime": "2021-09-13T13:08:27.8871578Z", "lastModifiedDateTime": "2021-09-14T15:14:24.624932Z", "changeKey": "73p1z1T9xUKc8HVNwAwcvgAAR5r+mw==", "categories": [],
          "transactionId": "f9a93e83-2e8f-a9aa-29af-17b4fe87e221", "originalStartTimeZone": "India Standard Time", "originalEndTimeZone": "India Standard Time", "iCalUId": "040000008200E00074C5B7101A82E008",
          "reminderMinutesBeforeStart": 15, "isReminderOn": true, "subject": "All APIs Testing", "sensitivity": "normal", "isAllDay": false, "isCancelled": false, "isOrganizer": true, "showAs": "busy", "type": "singleInstance",
          "recurrence": null, "responseStatus": { "response": "organizer", "time": "0001-01-01T00:00:00Z" }, "body": { "contentType": "text", "content": "Microsoft Teams meeting\r\nSecond line" },
          "start": { "dateTime": "2021-09-14T08:00:00.0000000", "timeZone": "UTC" }, "end": { "dateTime": "2021-09-14T08:30:00.0000000", "timeZone": "UTC" },
          "location": { "displayName": "Singapore; Floor 3, left", "locationType": "default" },
          "attendees": [ { "type": "optional", "status": { "response": "tentativelyAccepted", "time": "0001-01-01T00:00:00Z" }, "emailAddress": { "name": "admin@contoso.com", "address": "admin@contoso.com" } } ],
          "organizer": { "emailAddress": { "name": "Samantha Booth", "address": "samanthab@contoso.com" } }, "onlineMeeting": { "joinUrl": "https://teams.microsoft.com/l/meetup-join/19%3ameeting" }
        }
        """;

    [Fact]
    public void The_example_of_the_documentation_is_understood()
    {
        var item = Read(Json(Example));
        Assert.Equal(("All APIs Testing", "Singapore; Floor 3, left", "Microsoft Teams meeting\nSecond line", "https://teams.microsoft.com/l/meetup-join/19%3ameeting"), (item.Title, item.Location, item.Description, item.JoinUrl));
        Assert.Equal(("Asia/Kolkata", "2021-09-14T13:30:00", "2021-09-14T14:00:00"), (item.Start.Zone!.Id, $"{item.Start.Local:s}", $"{item.End.Local:s}"));
        Assert.Equal(("040000008200E00074C5B7101A82E008", -15), (item.Uid, Assert.Single(item.Reminders).Offset!.Value.TotalMinutes));

        // Whoever organises does so with the address of the mailbox, whatever the service calls it.
        Assert.Equal((Me, "Samantha Booth"), (item.Organizer!.Address, item.Organizer.Name));
        Assert.Equal(("admin@contoso.com", AttendeeRole.Optional, ResponseStatus.Tentative), (item.Attendees[0].Address, item.Attendees[0].Role, item.Attendees[0].Response));
    }

    [Theory]
    [InlineData("""{"type":"daily","interval":3}""", """{"type":"noEnd"}""", "FREQ=DAILY;INTERVAL=3")]
    [InlineData("""{"type":"weekly","interval":2,"daysOfWeek":["monday","thursday"],"firstDayOfWeek":"sunday"}""", """{"type":"numbered","numberOfOccurrences":10}""", "FREQ=WEEKLY;INTERVAL=2;BYDAY=MO,TH;WKST=SU;COUNT=10")]
    [InlineData("""{"type":"absoluteMonthly","interval":1,"dayOfMonth":14}""", """{"type":"endDate","endDate":"2027-03-31"}""", "FREQ=MONTHLY;INTERVAL=1;BYMONTHDAY=14;UNTIL=20270331T215959Z")]
    [InlineData("""{"type":"relativeMonthly","interval":1,"daysOfWeek":["tuesday"],"index":"last"}""", """{"type":"noEnd"}""", "FREQ=MONTHLY;INTERVAL=1;BYDAY=TU;BYSETPOS=-1")]
    [InlineData("""{"type":"relativeMonthly","interval":2,"daysOfWeek":["friday"],"index":"second"}""", """{"type":"noEnd"}""", "FREQ=MONTHLY;INTERVAL=2;BYDAY=FR;BYSETPOS=2")]
    [InlineData("""{"type":"absoluteYearly","interval":1,"dayOfMonth":14,"month":9}""", """{"type":"noEnd"}""", "FREQ=YEARLY;INTERVAL=1;BYMONTH=9;BYMONTHDAY=14")]
    [InlineData("""{"type":"relativeYearly","interval":1,"daysOfWeek":["monday"],"index":"first","month":9}""", """{"type":"noEnd"}""", "FREQ=YEARLY;INTERVAL=1;BYMONTH=9;BYDAY=MO;BYSETPOS=1")]
    public void Each_pattern_goes_there_and_back(string pattern, string range, string rule)
    {
        var json = Series(pattern, range);
        Assert.Contains($"RRULE:{rule}\r\n", _reader.Read(json), StringComparison.Ordinal);
        var written = _writer.Write(Read(json))["recurrence"]!;
        Assert.True(JsonNode.DeepEquals(Json(pattern), written["pattern"]), written["pattern"]!.ToJsonString());
        foreach (var (name, value) in Json(range))
        {
            Assert.Equal($"{value}", $"{written["range"]![name]}");
        }

        Assert.Equal(("2026-09-14", "W. Europe Standard Time"), ((string?)written["range"]!["startDate"], (string?)written["range"]!["recurrenceTimeZone"]));
    }

    [Fact]
    public void A_series_brings_its_changed_and_its_cancelled_occurrences()
    {
        // On both sides of the end of summer time. The third one was moved to the evening, the fourth is cancelled.
        var json = Series("""{"type":"weekly","interval":1,"daysOfWeek":["monday"],"firstDayOfWeek":"monday"}""", """{"type":"noEnd"}""");
        json["cancelledOccurrences"] = new JsonArray("OID.AAMkADBm=.2026-10-26");
        json["exceptionOccurrences"] = new JsonArray(Json("""
            {"id":"x","type":"exception","originalStart":"2026-09-28T07:00:00Z","originalStartTimeZone":"W. Europe Standard Time","subject":"Moved","showAs":"free","start":{"dateTime":"2026-09-28T16:00:00.0000000","timeZone":"UTC"},"end":{"dateTime":"2026-09-28T17:00:00.0000000","timeZone":"UTC"}}
            """));
        var content = Parser.Parse(_reader.Read(json), ParseLimits.Stored);
        var series = (CalendarEvent)content.Main!;
        var moved = content.Events.Single(item => item.RecurrenceId is not null);
        Assert.Equal((ParseStatus.Ok, "20261026T080000Z"), (content.Status, OccurrenceKey.Format(Assert.Single(series.Recurrence!.ExcludedDates))));
        Assert.Equal(("20260928T070000Z", "Moved", "2026-09-28T18:00:00", ShowAs.Free, series.Uid), (moved.OccurrenceKey, moved.Title, $"{moved.Start.Local:s}", moved.ShowAs, moved.Uid));
    }

    [Theory]
    [InlineData("2026-09-14T00:00:00.0000000", "2026-09-16T00:00:00.0000000")]
    [InlineData("2026-09-13T22:00:00.0000000", "2026-09-15T22:00:00.0000000")]
    public void A_day_is_a_day_whichever_way_the_service_writes_midnight(string start, string end)
    {
        var json = Json(Example);
        (json["isAllDay"], json["originalStartTimeZone"]) = (true, "W. Europe Standard Time");
        (json["start"], json["end"]) = (Json($$"""{"dateTime":"{{start}}","timeZone":"UTC"}"""), Json($$"""{"dateTime":"{{end}}","timeZone":"UTC"}"""));
        var item = Read(json);
        Assert.Equal((TimeKind.Date, "2026-09-14", "2026-09-16"), (item.Start.Kind, $"{item.Start.Date:uuuu-MM-dd}", $"{item.End.Date:uuuu-MM-dd}"));
        var written = _writer.Write(item);
        Assert.Equal((true, "2026-09-14T00:00:00", "UTC"), ((bool)written["isAllDay"]!, (string?)written["start"]!["dateTime"], (string?)written["start"]!["timeZone"]));
    }

    [Fact]
    public void Only_what_has_changed_is_sent_and_of_a_foreign_meeting_only_the_private_side()
    {
        var before = Read(Json(Example));
        Assert.Empty(_writer.Compare(before, before, isMine: true));
        Assert.Equal("""{"subject":"New"}""", _writer.Compare(before, before with { Title = "New" }, isMine: true).ToJsonString());
        Assert.Equal("""{"showAs":"free"}""", _writer.Compare(before, before with { Title = "New", ShowAs = ShowAs.Free }, isMine: false).ToJsonString());
        Assert.Equal("""{"isReminderOn":false}""", _writer.Compare(before, before with { Reminders = [] }, isMine: false).ToJsonString());

        // An answer of an attendee is for the service to note, so nobody is written to again.
        Assert.Empty(_writer.Compare(before, before with { Attendees = [before.Attendees[0] with { Response = ResponseStatus.Accepted }] }, isMine: true));

        // A repetition is taken away by saying so.
        var series = Read(Series("""{"type":"daily","interval":1}""", """{"type":"noEnd"}"""));
        Assert.Equal("""{"recurrence":null}""", _writer.Compare(series, series with { Recurrence = null }, isMine: true).ToJsonString());

        // A series that begins on another day says so in both places.
        var later = _writer.Compare(series, series with { Start = series.Start.Plus(NodaTime.Period.FromDays(1)), End = series.End.Plus(NodaTime.Period.FromDays(1)) }, isMine: true);
        Assert.Equal(("2026-09-15", "2026-09-15T09:00:00"), ((string?)later["recurrence"]!["range"]!["startDate"], (string?)later["start"]!["dateTime"]));
    }

    [Fact]
    public void Nothing_in_an_event_can_write_lines_of_its_own()
    {
        var json = Json(Example);
        json["subject"] = "One\r\nATTENDEE:mailto:eve@example.org\r\nX:;,\\";
        json["organizer"]!["emailAddress"]!["name"] = "Eve\"\r\nATTENDEE:mailto:eve@example.org";
        json["attendees"]![0]!["emailAddress"]!["address"] = "a@example.org\r\nATTENDEE:mailto:eve@example.org";
        json["onlineMeeting"]!["joinUrl"] = "https://example.org/\r\nATTENDEE:mailto:eve@example.org";
        json["categories"] = new JsonArray("a,b\r\nATTENDEE:mailto:eve@example.org");
        var text = _reader.Read(json);
        Assert.Single(text.Replace("\r\n ", "", StringComparison.Ordinal).Split("\r\n"), line => line.StartsWith("ATTENDEE", StringComparison.Ordinal));
        Assert.Equal("One\nATTENDEE:mailto:eve@example.org\nX:;,\\", Read(json).Title);
        Assert.All(text.Split("\r\n"), line => Assert.True(System.Text.Encoding.UTF8.GetByteCount(line) <= 75, line));
    }

    [Fact]
    public void What_the_editor_makes_of_a_text_is_what_the_service_gets()
    {
        var raw = _reader.Read(Series("""{"type":"daily","interval":1}""", """{"type":"noEnd"}"""));
        var changed = Editor.UpdateEventOccurrence(raw, "20260916T070000Z", new() { Title = "Another" }, new(NodaTime.Instant.FromUtc(2026, 9, 1, 0, 0), [Me]));
        var content = Parser.Parse(changed, ParseLimits.Stored);
        Assert.Equal("Another", content.Events.Single(item => item.OccurrenceKey == "20260916T070000Z").Title);
        Assert.Equal("Every day", ((CalendarEvent)content.Main!).Title);
    }

    private CalendarEvent Read(JsonObject json) => (CalendarEvent)Parser.Parse(_reader.Read(json), ParseLimits.Stored).Main!;

    private static JsonObject Series(string pattern, string range) => Json($$"""
        {"id":"AAMkADBm=","iCalUId":"series","type":"seriesMaster","subject":"Every day","originalStartTimeZone":"W. Europe Standard Time","isAllDay":false,
         "start":{"dateTime":"2026-09-14T07:00:00.0000000","timeZone":"UTC"},"end":{"dateTime":"2026-09-14T08:00:00.0000000","timeZone":"UTC"},"recurrence":{"pattern":{{pattern}},"range":{{range}} } }
        """);

    private static JsonObject Json(string text) => (JsonObject)JsonNode.Parse(text)!;
}
