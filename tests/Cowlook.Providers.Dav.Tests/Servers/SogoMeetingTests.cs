using Cowlook.Core.Calendar;
using Cowlook.Core.Providers;
using NodaTime;
using Xunit;

namespace Cowlook.Providers.Dav.Tests.Servers;

/// <summary>
/// What SOGo does with a meeting without being asked (D-27, spike G4 row e). It decides whether cowlook sends mail.
/// </summary>
[Trait("Category", "Server")]
[Collection(SogoServer.Name)]
public sealed class SogoMeetingTests : IAsyncLifetime
{
    private const string Organizer = "any@rig.test";
    private const string Attendee = "catchall@rig.test";

    private static readonly EditContext Context = new(Samples.Now, [Organizer]);

    private readonly string _id = Guid.NewGuid().ToString("N");
    private readonly TestServer _server = TestServer.Sogo();
    private ImapInbox _attendeeInbox = null!;
    private ImapInbox _organizerInbox = null!;
    private ICalendarProvider _organizer = null!;
    private ICalendarProvider _attendee = null!;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static string CalendarOf(string address) => $"/SOGo/dav/{address}/Calendar/personal/";

    public async ValueTask InitializeAsync()
    {
        _organizer = _server.Open(Organizer, TestServer.RigPassword).Calendars;
        _attendee = _server.Open(Attendee, TestServer.RigPassword).Calendars;

        // SOGo enters a meeting only into a calendar that exists, and it makes the calendar at the first visit.
        await _attendee.ListCalendarsAsync(Token);
        _attendeeInbox = await ImapInbox.OpenAsync(Attendee, TestServer.RigPassword);
        _organizerInbox = await ImapInbox.OpenAsync(Organizer, TestServer.RigPassword);
    }

    public async ValueTask DisposeAsync()
    {
        // Whatever a failed test left behind. The copy of the attendee goes last, because SOGo answers its deletion.
        foreach (var (calendars, address) in new[] { (_organizer, Organizer), (_attendee, Attendee) })
        {
            if (await FindCopyAsync(calendars, address, CancellationToken.None) is { } copy)
            {
                await calendars.DeleteAsync(copy.Key, copy.Version!, CancellationToken.None);
                await Task.Delay(TimeSpan.FromSeconds(3));
            }
        }

        await _attendeeInbox.RemoveAsync(_id);
        await _organizerInbox.RemoveAsync(_id);
        await _attendeeInbox.DisposeAsync();
        await _organizerInbox.DisposeAsync();
        _server.Dispose();
    }

    [Theory]
    [InlineData("", "", true)]
    [InlineData(";SCHEDULE-AGENT=CLIENT", "", false)]
    [InlineData(";SCHEDULE-AGENT=NONE", "", false)]
    [InlineData("", ";SCHEDULE-AGENT=CLIENT", true)]
    [InlineData("", ";SCHEDULE-AGENT=NONE", true)]
    public async Task Only_a_mark_on_the_organiser_stops_the_mail_and_nothing_stops_the_entry(string atOrganizer, string atAttendee, bool isMailed)
    {
        var raw = Create()
            .Replace("ORGANIZER;", $"ORGANIZER{atOrganizer};", StringComparison.Ordinal).Replace("ATTENDEE;", $"ATTENDEE{atAttendee};", StringComparison.Ordinal);
        var stored = (await _organizer.CreateAsync(new(CalendarOf(Organizer), _id, PayloadFormat.ICalendar, raw), Token)).Current!;
        await ExpectMailAsync(_attendeeInbox, isMailed ? ["REQUEST"] : []);
        Assert.NotNull(await FindCopyAsync(_attendee, Attendee, Token));

        var start = Samples.In("Europe/Berlin", "2027-03-22T11:00");
        stored = await UpdateAsync(stored, new() { Times = (start, start.Plus(Period.FromHours(1))) });
        await ExpectMailAsync(_attendeeInbox, isMailed ? ["REQUEST", "REQUEST"] : []);
        var copy = await FindCopyAsync(_attendee, Attendee, Token);
        Assert.Equal("2027-03-22T11:00+01:00", Samples.Format(Samples.ReadEvent(copy!.Raw).Start));

        // The description is no reason for a mail, but it arrives in the calendar.
        stored = await UpdateAsync(stored, new() { Description = "Agenda" });
        await ExpectMailAsync(_attendeeInbox, isMailed ? ["REQUEST", "REQUEST"] : []);
        Assert.Equal("Agenda", Samples.ReadEvent((await FindCopyAsync(_attendee, Attendee, Token))!.Raw).Description);

        await _organizer.DeleteAsync(stored.Key, stored.Version!, Token);
        await ExpectMailAsync(_attendeeInbox, isMailed ? ["REQUEST", "REQUEST", "CANCEL"] : []);
        Assert.Null(await FindCopyAsync(_attendee, Attendee, Token));
    }

    [Fact]
    public async Task An_answer_reaches_the_organiser_by_mail_and_in_the_calendar_and_applying_it_mails_nobody()
    {
        await _organizer.CreateAsync(new(CalendarOf(Organizer), _id, PayloadFormat.ICalendar, Create()), Token);
        var copy = (await FindCopyAsync(_attendee, Attendee, Token))!;
        await _attendee.UpdateAsync(copy with
        {
            Raw = Samples.Editor.SetResponse(copy.Raw, null, Attendee, ResponseStatus.Accepted, Context with { UserAddresses = [Attendee] })
        }, Token);
        await ExpectMailAsync(_organizerInbox, ["REPLY"]);
        var stored = (await FindCopyAsync(_organizer, Organizer, Token))!;
        Assert.Equal(ResponseStatus.Accepted, Samples.ReadEvent(stored.Raw).Attendees.Single().Response);

        // The organiser applies another answer, as after a mail from outside.
        var applied = await _organizer.UpdateAsync(stored with { Raw = Samples.Editor.SetResponse(stored.Raw, null, Attendee, ResponseStatus.Declined, Context) }, Token);
        Assert.Equal(ResponseStatus.Declined, Samples.ReadEvent(applied.Current!.Raw).Attendees.Single().Response);
        await ExpectMailAsync(_attendeeInbox, ["REQUEST"]);
        await ExpectMailAsync(_organizerInbox, ["REPLY"]);
    }

    private string Create() => Samples.Editor.CreateEvent(new()
    {
        Uid = _id,
        Title = "Meeting " + _id,
        Start = Samples.In("Europe/Berlin", "2027-03-22T09:00"),
        End = Samples.In("Europe/Berlin", "2027-03-22T10:00"),
        Organizer = new(Organizer, "Andy", null),
        Attendees = [new(Attendee, "Carla")]
    }, Context);

    private async Task<RemoteObject> UpdateAsync(RemoteObject item, EventPatch patch)
    {
        var result = await _organizer.UpdateAsync(item with { Raw = Samples.Editor.UpdateEvent(item.Raw, patch, ExceptionHandling.Fail, Context) }, Token);
        Assert.Equal(WriteOutcome.Applied, result.Outcome);
        return result.Current!;
    }

    /// <summary>SOGo gives the copies of all people the same name.</summary>
    private async Task<RemoteObject?> FindCopyAsync(ICalendarProvider calendars, string address, CancellationToken cancellationToken) =>
        (await calendars.FetchAsync(CalendarOf(address), [$"{CalendarOf(address)}{_id}.ics"], cancellationToken)).Objects.SingleOrDefault();

    /// <summary>Waits for the messages, and a moment longer for one that should not come.</summary>
    private async Task ExpectMailAsync(ImapInbox inbox, string[] expected)
    {
        for (var attempt = 0; attempt < 20 && (await inbox.FindMethodsAsync(_id)).Count < expected.Length; attempt++)
        {
            await Task.Delay(500, Token);
        }

        await Task.Delay(1_500, Token);
        Assert.Equal(expected, await inbox.FindMethodsAsync(_id));
    }
}
