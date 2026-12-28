using Cowlook.Contracts;
using Cowlook.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MimeKit;
using Xunit;

namespace Cowlook.Integration.Tests;

/// <summary>Invitations, answers and cancellations by mail against the calendar (architecture/09, section 10).</summary>
public sealed class InvitationTests(CowlookServer server)
{
    private static readonly CowlookJsonContext Contract = CowlookJsonContext.Default;
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_invitation_is_answered_updated_and_cancelled_by_mail()
    {
        using var client = await GroupwareClient.OpenAsync(server);
        await client.CreateEventAsync(new(GroupwareClient.At("2027-01-04T10:30:00"), GroupwareClient.At("2027-01-04T12:00:00"), "Already there"));
        var me = client.User.Address;
        var first = await DeliverAsync(client, Invitations.Letter("REQUEST", me, "meeting", "Budget", lines: "LOCATION:Room 7"));
        var card = await GetAsync(client, first);
        Assert.Equal(("request", "new", "Budget", "Room 7", "2027-01-04T10:00:00", true, "needsAction", null),
            (card.Method, card.State, card.Title, card.Location, card.DisplayStart, card.IsInvited, card.MyResponse, card.EventId));
        Assert.Equal(["respond"], card.Actions!);
        Assert.Equal(["Already there"], card.Conflicts!.Select(row => row.Title));
        Assert.False(card.InformsOrganizer);
        Assert.Empty((await client.QueryAsync("2027-01-04T08:00:00Z", "2027-01-04T09:15:00Z")).Items);

        card = await AnswerAsync(client, first, "accepted");
        Assert.Equal(("current", "accepted"), (card.State, card.MyResponse));
        Assert.Equal(["respond", "show"], card.Actions!);
        var row = Assert.Single((await client.QueryAsync("2027-01-04T08:00:00Z", "2027-01-04T09:15:00Z")).Items);
        Assert.Equal((card.EventId, "Budget", "accepted", false, true), (row.EventId, row.Title, row.MyResponse, row.CanEdit, row.CanRespond));
        Assert.Contains("X-MAILER:other", await client.ReadRawAsync(row.EventId));
        Assert.DoesNotContain("METHOD", await client.ReadRawAsync(row.EventId), StringComparison.Ordinal);

        // Only the organiser can move it. A reminder is nobody else's business.
        using (var refused = await client.SendAsync("PATCH", $"events/{row.EventId}", new(new(Title: "Mine"), "UTC"), Contract.EventChangeRequest))
        {
            await refused.AssertProblemAsync(403, ProblemCodes.PermissionDenied);
        }

        Assert.Single((await client.ChangeEventAsync(row.EventId, new(new(Reminders: [new(MinutesBefore: 10)]), "UTC"))).Event.Reminders);

        // The organiser moves the meeting. The old mail is out of date from then on.
        var second = await DeliverAsync(client, Invitations.Letter("REQUEST", me, "meeting", "Budget", ":20270105T090000Z", ":20270105T100000Z", sequence: 1, stamp: "20261221T080000Z", lines: "LOCATION:Room 7"));
        card = await GetAsync(client, second);
        Assert.Equal("updated", card.State);
        Assert.Equal(["time"], card.Changes!);
        Assert.Equal(["respond", "show"], card.Actions!);
        card = await AnswerAsync(client, second, "declined");
        Assert.Equal(("current", "declined"), (card.State, card.MyResponse));
        Assert.Equal("outdated", (await GetAsync(client, first)).State);
        Assert.Empty((await client.QueryAsync("2027-01-05T00:00:00Z", "2027-01-06T00:00:00Z")).Items);
        Assert.Equal("2027-01-05T10:00:00", Assert.Single((await client.QueryAsync("2027-01-05T00:00:00Z", "2027-01-06T00:00:00Z", includeDeclined: true)).Items).DisplayStart);

        var stranger = await DeliverAsync(client, Invitations.Letter("CANCEL", me, "meeting", "Budget", ":20270105T090000Z", ":20270105T100000Z", from: "eve@example.org", sequence: 2, stamp: "20261222T080000Z"));
        card = await GetAsync(client, stranger);
        Assert.Equal(("foreignSender", false), (card.State, card.ApplyOnOpen));
        await ApplyAsync(client, stranger, "cancel");
        var third = await DeliverAsync(client, Invitations.Letter("CANCEL", me, "meeting", "Budget", ":20270105T090000Z", ":20270105T100000Z", sequence: 2, stamp: "20261222T080000Z"));
        card = await GetAsync(client, third);
        Assert.Equal(("updated", true), (card.State, card.ApplyOnOpen));
        card = await ApplyAsync(client, third, "cancel");
        Assert.Equal(("current", false), (card.State, card.ApplyOnOpen));
        Assert.Equal(["remove", "show"], card.Actions!);
        Assert.Equal("cancelled", (await client.GetAsync($"events/{card.EventId}?zone=UTC", Contract.EventDetail)).Summary.Status);
    }

    [Fact]
    public async Task Answers_of_attendees_are_recorded_and_an_older_one_never_wins()
    {
        using var client = await GroupwareClient.OpenAsync(server);
        var me = client.User.Address;
        var path = await client.FindCalendarPathAsync();
        await DavServer.Current.PutAsync(me, $"{path}own.ics", CalendarSamples.Event("own", "My meeting",
            lines: [$"ORGANIZER:mailto:{me}", "ATTENDEE;PARTSTAT=NEEDS-ACTION;RSVP=TRUE:mailto:ben@example.org", "ATTENDEE;PARTSTAT=NEEDS-ACTION;RSVP=TRUE:mailto:cleo@example.org"]));
        await client.SynchronizeAsync();
        var row = Assert.Single((await client.QueryAsync("2027-01-01T00:00:00Z", "2027-02-01T00:00:00Z")).Items);
        Assert.Equal((true, true, false), (row.IsOrganizer, row.CanEdit, row.CanRespond));

        var accepted = await DeliverAsync(client, Reply("ben@example.org", "ACCEPTED", "20261221T080000Z"));
        var declined = await DeliverAsync(client, Reply("ben@example.org", "DECLINED", "20261221T090000Z"));
        var foreign = await DeliverAsync(client, Reply("eve@example.org", "DECLINED", "20261221T090000Z"));

        // The newest mail is read first, as people do.
        var card = await GetAsync(client, declined);
        Assert.Equal(("reply", "updated", true, "declined"), (card.Method, card.State, card.ApplyOnOpen, card.Attendee!.Response));
        Assert.Equal("current", (await ApplyAsync(client, declined, "reply")).State);
        card = await ApplyAsync(client, accepted, "reply");
        Assert.Equal(("outdated", false), (card.State, card.ApplyOnOpen));
        Assert.Equal("foreignSender", (await ApplyAsync(client, foreign, "reply")).State);
        var detail = await client.GetAsync($"events/{row.EventId}?zone=UTC", Contract.EventDetail);
        Assert.Equal([("ben@example.org", "declined"), ("cleo@example.org", "needsAction")], detail.Attendees.Select(person => (person.Address, person.Response)));

        MimeMessage Reply(string attendee, string answer, string stamp) => Invitations.Letter("REPLY", attendee, "own", "My meeting", from: attendee, organizer: me, partstat: answer, stamp: stamp);
    }

    [Fact]
    public async Task What_is_no_invitation_for_this_person_can_be_added_and_nonsense_is_named()
    {
        using var client = await GroupwareClient.OpenAsync(server);
        var other = await DeliverAsync(client, Invitations.Letter("REQUEST", "somebody@example.org", "open", "Open house"));
        var card = await GetAsync(client, other);
        Assert.Equal((false, null), (card.IsInvited, card.MyResponse));
        Assert.Equal(["add"], card.Actions!);
        using (var refused = await client.SendAsync("POST", $"messages/{other}/invitation/actions/respond", new("accepted", "UTC"), Contract.InvitationAnswerRequest))
        {
            await refused.AssertProblemAsync(403, ProblemCodes.PermissionDenied);
        }

        card = await ApplyAsync(client, other, "add");
        Assert.Equal(("current", "Open house"), (card.State, Assert.Single((await client.QueryAsync("2027-01-01T00:00:00Z", "2027-02-01T00:00:00Z")).Items).Title));

        var broken = Invitations.Letter("REQUEST", client.User.Address, "broken", "Broken");
        ((TextPart)((Multipart)broken.Body!)[1]).Text = "this is no calendar";
        Assert.Equal("unreadable", (await GetAsync(client, await DeliverAsync(client, broken))).Method);

        var junk = await DeliverAsync(client, Invitations.Letter("REQUEST", client.User.Address, "junk", "Win a prize"), "Junk");
        Assert.Empty((await GetAsync(client, junk)).Actions!);
        var plain = await DeliverAsync(client, MailServer.Letter("Hello"));
        using var none = await client.Browser.GetAsync($"api/v1/messages/{plain}/invitation?zone=UTC", _token);
        await none.AssertProblemAsync(404, ProblemCodes.NotFound);
    }

    [Fact]
    public async Task A_stranger_cannot_make_the_reader_the_organiser_of_a_meeting()
    {
        // The calendar server would write to everybody on the list in the name of the reader.
        using var client = await GroupwareClient.OpenAsync(server);
        var me = client.User.Address;
        string[] crowd = [.. Enumerable.Range(1, 30).Select(number => $"ATTENDEE;PARTSTAT=NEEDS-ACTION;RSVP=TRUE:mailto:victim{number}@example.org"),
            "BEGIN:VALARM", "ACTION:EMAIL", "TRIGGER:-PT5M", "SUMMARY:Offer", "DESCRIPTION:Offer", "ATTENDEE:mailto:victim@example.org", "END:VALARM"];
        var request = await DeliverAsync(client, Invitations.Letter("REQUEST", me, "crowd", "Offer", organizer: me, lines: crowd));
        Assert.Empty((await GetAsync(client, request)).Actions!);
        Assert.Empty((await ApplyAsync(client, request, "add")).Actions!);
        using (var refused = await client.SendAsync("POST", $"messages/{request}/invitation/actions/respond", new("accepted", "UTC"), Contract.InvitationAnswerRequest))
        {
            await refused.AssertProblemAsync(403, ProblemCodes.PermissionDenied);
        }

        Assert.Empty((await client.QueryAsync("2027-01-01T00:00:00Z", "2027-02-01T00:00:00Z")).Items);
        var card = await ApplyAsync(client, await DeliverAsync(client, Invitations.Letter("PUBLISH", me, "crowd", "Offer", organizer: me, lines: crowd)), "add");
        var stored = await client.GetAsync($"events/{card.EventId}?zone=UTC", Contract.EventDetail);
        Assert.Equal(("Offer", false, 0, 0), (stored.Summary.Title, stored.Summary.IsOrganizer, stored.Attendees.Count, stored.Reminders.Count));

        // Neither does an event that is there already change hands.
        await AnswerAsync(client, await DeliverAsync(client, Invitations.Letter("REQUEST", me, "real", "Real meeting")), "accepted");
        var stolen = await DeliverAsync(client, Invitations.Letter("REQUEST", me, "real", "Offer", ":20270106T090000Z", ":20270106T100000Z", organizer: me, sequence: 3, stamp: "20261224T080000Z", lines: crowd));
        Assert.Equal("foreignSender", (await GetAsync(client, stolen)).State);
        Assert.Equal("Real meeting", (await client.GetAsync($"events/{(await ApplyAsync(client, stolen, "update")).EventId}?zone=UTC", Contract.EventDetail)).Summary.Title);
    }

    [Theory]
    [InlineData(";TZID=UTC+19:20270104T090000")]
    [InlineData(";TZID=Asia/Tokyo:00010101T000000")]
    [InlineData(";TZID=Asia/Tokyo:99991231T235959")]
    public async Task Times_nobody_can_mean_break_neither_the_card_nor_the_calendar(string start)
    {
        using var client = await GroupwareClient.OpenAsync(server);
        var card = await GetAsync(client, await DeliverAsync(client, Invitations.Letter("REQUEST", client.User.Address, "odd", "Odd", start, start)));
        Assert.True(card.Method is "request" or "unreadable", card.Method);
        var path = await client.FindCalendarPathAsync();
        await DavServer.Current.PutAsync(client.User.Address, $"{path}odd.ics", CalendarSamples.Event("odd", "Odd", start, start));
        await DavServer.Current.PutAsync(client.User.Address, $"{path}good.ics", CalendarSamples.Event("good", "Good"));
        await client.SynchronizeAsync();
        Assert.Contains((await client.QueryAsync("2027-01-01T00:00:00Z", "2027-02-01T00:00:00Z")).Items, item => item.Title == "Good");
    }

    [Fact]
    public async Task One_occurrence_of_a_series_is_moved_and_answered_by_mail()
    {
        using var client = await GroupwareClient.OpenAsync(server);
        var me = client.User.Address;
        var series = await DeliverAsync(client, Invitations.Letter("REQUEST", me, "series", "Stand-up", lines: "RRULE:FREQ=WEEKLY;COUNT=3"));
        await AnswerAsync(client, series, "accepted");
        var moved = await DeliverAsync(client, Invitations.Letter("REQUEST", me, "series", "Stand-up", ":20270112T090000Z", ":20270112T100000Z", sequence: 1, stamp: "20261222T080000Z", lines: "RECURRENCE-ID:20270111T090000Z"));
        var card = await GetAsync(client, moved);
        Assert.Equal(("updated", "20270111T090000Z"), (card.State, card.OccurrenceKey));
        card = await AnswerAsync(client, moved, "tentative");
        Assert.Equal(("current", "tentative"), (card.State, card.MyResponse));
        var rows = (await client.QueryAsync("2027-01-01T00:00:00Z", "2027-02-01T00:00:00Z")).Items;
        Assert.Equal([("2027-01-04T10:00:00", "accepted"), ("2027-01-12T10:00:00", "tentative"), ("2027-01-18T10:00:00", "accepted")], rows.Select(row => (row.DisplayStart, row.MyResponse!)));
    }

    private Task<InvitationCard> GetAsync(GroupwareClient client, Guid id) => client.GetAsync($"messages/{id}/invitation?zone=Europe/Berlin", Contract.InvitationCard);

    [Fact]
    public async Task Somebody_who_is_invited_writes_to_the_organiser_about_another_time()
    {
        using var client = await GroupwareClient.OpenAsync(server);
        var me = client.User.Address;
        var invitation = await DeliverAsync(client, Invitations.Letter("REQUEST", me, "meeting", "Budget", sequence: 2));
        var proposal = new TimeProposal(GroupwareClient.At("2027-01-06T14:00:00"), GroupwareClient.At("2027-01-06T15:00:00"), "Europe/Berlin", InvitationMessageId: invitation);
        var draft = await ComposeCalls.CreateAsync(client.Browser, new("new", Subject: "Another time", Text: "Wednesday would suit me", Proposal: proposal));
        Assert.Equal((true, me, "ben@example.org"), (draft.HasProposal, draft.From.Address, Assert.Single(draft.To).Address));

        // What the person writes besides changes nothing of the suggestion.
        draft = await ComposeCalls.SaveAsync(client.Browser, draft, ComposeCalls.ContentOf(draft) with { Html = "<p>Or later</p>" });
        Assert.True(draft.HasProposal);
        await ComposeCalls.WaitAsync(client.Browser, (await ComposeCalls.SendAsync(client.Browser, draft)).Id, Cowlook.Core.Repositories.SendStates.Done);
        var sent = await MimeMessage.LoadAsync(new MemoryStream(System.Text.Encoding.Latin1.GetBytes(Assert.Single(server.Submission.Received, message => message.From == me).Data)), _token);
        Assert.Equal("Or later", sent.TextBody!.Trim());
        var part = Assert.IsType<TextPart>(Assert.IsType<MultipartAlternative>(sent.Body)[^1]);
        Assert.Equal(("text/calendar", "COUNTER"), (part.ContentType.MimeType, part.ContentType.Parameters["method"]));
        Assert.Contains("SEQUENCE:2\n", part.Text.ReplaceLineEndings("\n"), StringComparison.Ordinal);
        Assert.Contains("DTSTART;TZID=Europe/Berlin:20270106T140000\n", part.Text.ReplaceLineEndings("\n"), StringComparison.Ordinal);

        // The same from the calendar, once the event is there. Whoever is not invited cannot ask.
        var card = await AnswerAsync(client, invitation, "tentative");
        Assert.True((await ComposeCalls.CreateAsync(client.Browser, new("new", Proposal: proposal with { InvitationMessageId = null, EventId = card.EventId }))).HasProposal);
        var own = await client.CreateEventAsync(new(GroupwareClient.At("2027-01-07T10:00:00"), GroupwareClient.At("2027-01-07T11:00:00"), "Mine"));
        using var refused = await client.SendAsync("POST", "drafts", new("new", Proposal: proposal with { InvitationMessageId = null, EventId = own.Summary.EventId }), Contract.DraftSeed);
        await refused.AssertProblemAsync(403, ProblemCodes.PermissionDenied);
    }

    [Fact]
    public async Task The_organiser_takes_over_a_time_that_an_attendee_suggests()
    {
        using var client = await GroupwareClient.OpenAsync(server);
        var me = client.User.Address;
        await DavServer.Current.PutAsync(me, $"{await client.FindCalendarPathAsync()}own.ics", CalendarSamples.Event("own", "My meeting",
            lines: [$"ORGANIZER:mailto:{me}", "ATTENDEE;PARTSTAT=ACCEPTED:mailto:ben@example.org", "ATTENDEE;PARTSTAT=ACCEPTED:mailto:cleo@example.org"]));
        await client.CreateEventAsync(new(GroupwareClient.At("2027-01-06T13:00:00"), GroupwareClient.At("2027-01-06T14:00:00"), "In the way"));
        await client.SynchronizeAsync();
        var before = (await client.QueryAsync("2027-01-01T00:00:00Z", "2027-02-01T00:00:00Z")).Items.Single(item => item.Title == "My meeting");
        var asked = await DeliverAsync(client, Letter("ben@example.org"));
        var foreign = await DeliverAsync(client, Letter("eve@example.org"));
        var card = await GetAsync(client, asked);
        Assert.Equal(("counter", "updated", "2027-01-06T13:30:00", before.DisplayStart, "ben@example.org", false), (card.Method, card.State, card.DisplayStart, card.CurrentStart, card.Attendee!.Address, card.ApplyOnOpen));
        Assert.Equal(["take", "show"], card.Actions!);
        Assert.Equal(["In the way"], card.Conflicts!.Select(row => row.Title));
        Assert.Equal("foreignSender", (await ApplyAsync(client, foreign, "time")).State);

        // The meeting stays in its own zone, whatever the attendee has written.
        card = await ApplyAsync(client, asked, "time");
        Assert.Equal(("current", null), (card.State, card.CurrentStart));
        Assert.Equal(["show"], card.Actions!);
        var after = (await client.QueryAsync("2027-01-01T00:00:00Z", "2027-02-01T00:00:00Z")).Items.Single(item => item.Title == "My meeting");
        Assert.Equal(("2027-01-06T13:30:00", "2027-01-06T14:30:00", before.Start.Kind, before.Start.Zone), (after.DisplayStart, after.DisplayEnd, after.Start.Kind, after.Start.Zone));
        Assert.Equal("current", (await ApplyAsync(client, asked, "time")).State);

        MimeMessage Letter(string attendee) => Invitations.Letter("COUNTER", attendee, "own", "My meeting", ":20270106T123000Z", ":20270106T133000Z", from: attendee, organizer: me, partstat: "TENTATIVE", stamp: "20261221T080000Z");
    }

    private static Task<InvitationCard> AnswerAsync(GroupwareClient client, Guid id, string response) =>
        client.SendAsync("POST", $"messages/{id}/invitation/actions/respond", new(response, "Europe/Berlin"), Contract.InvitationAnswerRequest, Contract.InvitationCard);

    private static Task<InvitationCard> ApplyAsync(GroupwareClient client, Guid id, string change) =>
        client.SendAsync("POST", $"messages/{id}/invitation/actions/apply", new(change, "Europe/Berlin"), Contract.InvitationApplyRequest, Contract.InvitationCard);

    private async Task<Guid> DeliverAsync(GroupwareClient client, MimeMessage letter, string folder = "INBOX")
    {
        await client.User.DeliverAsync(server, folder, letter);
        return await server.Services.InScopeAsync(client.User.Scope, async services =>
            (await services.GetRequiredService<CowlookDbContext>().MessageDetails.SingleAsync(row => row.InternetMessageId == letter.MessageId, _token)).MessageId);
    }
}
