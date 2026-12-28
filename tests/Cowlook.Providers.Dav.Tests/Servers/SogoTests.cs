using Cowlook.Core.Calendar;
using Cowlook.Core.Contacts;
using Cowlook.Core.Providers;
using Cowlook.Providers.Dav.Contacts;
using Cowlook.Providers.Dav.Protocol;
using Cowlook.Providers.Dav.Tests.Protocol;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Cowlook.Providers.Dav.Tests.Servers;

/// <summary>The SOGo dialect against mailcow (part of spike G4).</summary>
[Trait("Category", "Server")]
[Collection(SogoServer.Name)]
public sealed class SogoTests : IDisposable
{
    private const string User = "any@rig.test";

    private readonly TestServer _server = TestServer.Sogo();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private ServerContract Contract => new(_server, User, TestServer.RigPassword);

    public void Dispose() => _server.Dispose();

    [Fact]
    public Task Calendars_are_created_renamed_and_deleted() => Contract.CalendarsAreManagedAsync();

    [Fact]
    public Task Events_are_written_although_SOGo_ignores_preconditions() => Contract.EventsAreWrittenWithPreconditionsAsync();

    [Fact]
    public Task Resources_are_moved() => Contract.ResourcesAreMovedAsync();

    [Fact]
    public Task Changes_are_found_with_tags_and_versions() => Contract.ChangesAreFoundAsync();

    [Fact]
    public Task Ranges_are_queried() => Contract.RangesAreQueriedAsync();

    [Fact]
    public Task Tasks_are_written() => Contract.TasksAreWrittenAsync();

    [Fact]
    public Task Series_survive_the_server() => Contract.SeriesSurviveTheServerAsync();

    [Fact]
    public async Task Another_mailcow_is_found_by_the_name_of_its_host()
    {
        var (factory, credential) = (ExternalCalendarTests.Factory(TestServer.LoadRigAuthority()), new GroupwareCredential(User, TestServer.RigPassword));
        using var opened = await factory.OpenAsync(new("https://mail.rig.test/"), credential, Token);
        var personal = Assert.Single(await opened.Provider.ListCalendarsAsync(Token), calendar => calendar.Key.EndsWith("/personal/", StringComparison.Ordinal));
        Assert.Equal($"/SOGo/dav/{User}/Calendar/personal/", personal.Key);
        var id = Guid.CreateVersion7();
        var created = await opened.Provider.CreateAsync(new(personal.Key, $"{id}", PayloadFormat.ICalendar,
            $"BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:-//Test//EN\r\nBEGIN:VEVENT\r\nUID:{id}\r\nDTSTAMP:20270101T000000Z\r\nDTSTART:20270104T090000Z\r\nDTEND:20270104T100000Z\r\nSUMMARY:Found\r\nEND:VEVENT\r\nEND:VCALENDAR\r\n"), Token);
        Assert.Contains("SUMMARY:Found", created.Current!.Raw, StringComparison.Ordinal);
        Assert.Equal(WriteOutcome.Applied, (await opened.Provider.DeleteAsync(created.Current.Key, created.Current.Version!, Token)).Outcome);

        var refused = await Assert.ThrowsAsync<ProviderException>(() => factory.OpenAsync(new("https://mail.rig.test/SOGo/dav/"), credential with { Password = "wrong" }, Token));
        Assert.Equal(ProviderErrorKind.AuthenticationFailed, refused.Kind);
    }

    [Fact]
    public Task Contacts_are_written() => Contract.ContactsAreWrittenAsync();

    [Fact]
    public async Task The_default_calendar_takes_invitations_and_cannot_be_deleted()
    {
        var calendars = _server.Open(User, TestServer.RigPassword).Calendars;
        var info = await calendars.GetInfoAsync(Token);
        Assert.Equal(new(SchedulingMode.Server, SchedulingMode.Server), info.Scheduling);
        Assert.Equal([User], info.OrganizerAddresses);
        var personal = Assert.Single(await calendars.ListCalendarsAsync(Token), item => item.Key.EndsWith("/personal/", StringComparison.Ordinal));
        Assert.Equal((CalendarAccess.Owner, CalendarKind.Own, User), (personal.Access, personal.Kind, personal.OwnerAddress));
        Assert.True(personal.Capabilities.HasFlag(CalendarCapabilities.Attendees | CalendarCapabilities.WriteEvents));
        Assert.False(personal.Capabilities.HasFlag(CalendarCapabilities.ManageCalendar));
        Assert.False(personal.Capabilities.HasFlag(CalendarCapabilities.FloatingTimes));
    }

    [Fact]
    public async Task The_directory_of_the_domain_can_be_copied()
    {
        var contacts = _server.Open(User, TestServer.RigPassword).Contacts;
        var directory = Assert.Single(await contacts.ListAddressBooksAsync(Token), book => book.Kind == AddressBookKind.Directory);
        Assert.False(directory.IsWritable);
        var cache = new MemoryCache();
        await cache.SyncAsync(contacts, directory.Key);
        var people = cache.Objects.Values.Select(item => new ContactCardParser().Parse(item.Raw, ParseLimits.Stored).Contact!).ToList();
        Assert.Contains(people, person => person.DisplayName == "Andy Any" && person.Emails[0].Address == User);

        // It has no tag, but its versions are stable.
        var again = await cache.SyncAsync(contacts, directory.Key);
        Assert.Equal((0, 0), (again.Upserts.Count, again.Removed.Count));
    }

    [Fact]
    public Task A_second_object_with_the_same_uid_is_found_and_not_written() => Contract.InCalendarAsync(async calendar =>
    {
        var calendars = _server.Open(User, TestServer.RigPassword).Calendars;
        var uid = Guid.NewGuid().ToString("D");
        var raw = Samples.Editor.CreateEvent(new() { Uid = uid, Start = Samples.Day(2027, 1, 4), End = Samples.Day(2027, 1, 5) }, Samples.Context);
        var first = await calendars.CreateAsync(new(calendar.Key, uid, PayloadFormat.ICalendar, raw), Token);
        var second = await calendars.CreateAsync(new(calendar.Key, "other", PayloadFormat.ICalendar, raw), Token);
        Assert.Equal((WriteOutcome.AlreadyExists, first.Current), (second.Outcome, second.Current));
    });

    [Fact]
    public Task Nothing_is_sent_that_SOGo_would_damage() => Contract.InCalendarAsync(async calendar =>
    {
        var calendars = _server.Open(User, TestServer.RigPassword).Calendars;
        var floating = Samples.Event("DTSTART:20270104T090000");
        var refusal = await Assert.ThrowsAsync<ProviderException>(() => calendars.CreateAsync(new(calendar.Key, "f", PayloadFormat.ICalendar, floating), Token));
        Assert.Equal(ProviderErrorKind.Rejected, refusal.Kind);
        Assert.Empty((await calendars.FetchAsync(calendar.Key, [calendar.Key + "f.ics"], Token)).Objects);
        var stored = await calendars.CreateAsync(new(calendar.Key, "f", PayloadFormat.ICalendar,
            Samples.Editor.ResolveFloatingTimes(floating, NodaTime.DateTimeZoneProviders.Tzdb["Europe/Berlin"])), Token);
        Assert.Equal("2027-01-04T09:00+01:00", Samples.Format(Samples.ReadEvent(stored.Current!.Raw).Start));
    });

    [Fact]
    public Task Only_the_expected_lines_differ_after_SOGo_stored_an_object() => Contract.InCalendarAsync(async calendar =>
    {
        var calendars = _server.Open(User, TestServer.RigPassword).Calendars;
        var uid = Guid.NewGuid().ToString("D");
        var raw = Samples.Editor.CreateEvent(new()
        {
            Uid = uid,
            Title = "Büro, lang genug, dass die Zeile gefaltet werden muss, weil sie mehr als 75 Oktette hat",
            Start = Samples.In("Europe/Berlin", "2027-03-22T09:00"),
            End = Samples.In("Europe/Berlin", "2027-03-22T10:00"),
            Reminders = [new(null, NodaTime.Duration.FromMinutes(-15))]
        }, Samples.Context);
        var stored = await calendars.CreateAsync(new(calendar.Key, uid, PayloadFormat.ICalendar, raw), Token);
        static string[] Lines(string text) => [.. text.Replace("\r\n ", "", StringComparison.Ordinal).Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Order(StringComparer.Ordinal)];
        Assert.Equal(["CLASS:PUBLIC"], Lines(stored.Current!.Raw).Except(Lines(raw)));
        Assert.Empty(Lines(raw).Except(Lines(stored.Current.Raw)));
    });

    [Fact]
    public async Task A_certificate_of_an_unknown_authority_is_refused()
    {
        using var client = new DavClient(new DavOptions { BaseUrl = _server.Options.BaseUrl }.Validate(), NullLogger<DavClient>.Instance);
        var failure = await Assert.ThrowsAsync<ProviderException>(() => client.SendAsync(new("OPTIONS", "/SOGo/dav/"), new(User, "never sent"), Token));
        Assert.Equal(ProviderErrorKind.TlsFailure, failure.Kind);
    }

    [Fact]
    public async Task Another_account_cannot_be_named_in_a_key()
    {
        var calendars = _server.Open(User, TestServer.RigPassword).Calendars;
        var refusal = await Assert.ThrowsAsync<ProviderException>(() =>
            calendars.FetchAsync("/SOGo/dav/large@rig.test/Calendar/personal/", ["/SOGo/dav/large@rig.test/Calendar/personal/x.ics"], Token));
        Assert.Equal(ProviderErrorKind.NotFound, refusal.Kind);
    }

    [Fact]
    public async Task A_calendar_is_shared_with_a_colleague_who_adds_it_and_loses_it_again()
    {
        const string Colleague = "plain@rig.test";
        var (mine, theirs) = (_server.Open(User, TestServer.RigPassword).Calendars, _server.Open(Colleague, TestServer.RigPassword).Calendars);
        var id = Guid.CreateVersion7();
        var calendar = await mine.CreateCalendarAsync(new(id, "Shared work", "#107C10", CalendarContents.Events | CalendarContents.Tasks), Token);
        try
        {
            Assert.True(calendar.Capabilities.HasFlag(CalendarCapabilities.Sharing));
            var sharing = mine.Sharing!;
            Assert.Equal("Paula Plain", await sharing.FindPersonAsync(Colleague, Token));
            Assert.Null(await sharing.FindPersonAsync("nobody-there@rig.test", Token));

            // At first there is only everybody, with what mailcow has decided for them.
            var everybody = Assert.Single(await sharing.ListGrantsAsync(calendar.Key, Token));
            Assert.Equal((null, new(ShareLevel.Read, ShareLevel.Busy, ShareLevel.Busy, false, false)), (everybody.Person, everybody.Rights));
            var closed = new CalendarRights(ShareLevel.None, ShareLevel.None, ShareLevel.None, false, false);
            await sharing.SetGrantAsync(calendar.Key, null, closed, Token);
            Assert.Equal(closed, Assert.Single(await sharing.ListGrantsAsync(calendar.Key, Token)).Rights);
            Assert.DoesNotContain(await theirs.Sharing!.ListOfferedAsync(User, Token), offered => offered.Key == calendar.Key);

            foreach (var rights in new CalendarRights[]
            {
                new(ShareLevel.Respond, ShareLevel.Read, ShareLevel.None, true, false), new(ShareLevel.Busy, ShareLevel.None, ShareLevel.Busy, false, false),
                new(ShareLevel.Read, ShareLevel.Busy, ShareLevel.Busy, false, false)
            })
            {
                await sharing.SetGrantAsync(calendar.Key, Colleague, rights, Token);
                Assert.Equal(new CalendarGrant(Colleague, false, "Paula Plain", rights), (await sharing.ListGrantsAsync(calendar.Key, Token)).Single(grant => grant.Person is not null));
            }

            await mine.CreateAsync(Event("Open"), Token);
            await mine.CreateAsync(Event("Secret", "CLASS:PRIVATE\r\n"), Token);
            var shown = Assert.Single(await theirs.Sharing!.ListOfferedAsync(User, Token), offered => offered.Key == calendar.Key);
            Assert.Equal(("Shared work", CalendarAccess.ReadOnly, CalendarKind.SharedWithMe, User), (shown.Name, shown.Access, shown.Kind, shown.OwnerAddress));
            for (var count = 0; count < 2; count++)
            {
                await theirs.Sharing.SubscribeAsync(User, shown.Key, Token);
            }

            var added = Assert.Single(await theirs.ListCalendarsAsync(Token), item => item.OwnerAddress == User);
            Assert.Equal(("Shared work", CalendarAccess.ReadOnly, CalendarCapabilities.Unsubscribe), (added.Name, added.Access, added.Capabilities));
            Assert.EndsWith($"_{id}/", added.Key, StringComparison.Ordinal);
            var seen = string.Concat((await theirs.QueryRangeAsync(added.Key, new(NodaTime.Instant.FromUtc(2027, 1, 1, 0, 0), NodaTime.Instant.FromUtc(2027, 2, 1, 0, 0)), CalendarContents.Events, Token)).Select(item => item.Raw));
            Assert.Contains("SUMMARY:Open", seen, StringComparison.Ordinal);
            Assert.DoesNotContain("Secret", seen, StringComparison.Ordinal);

            // Now they may write, and what they write is there for the owner.
            await sharing.SetGrantAsync(calendar.Key, Colleague, new(ShareLevel.Write, ShareLevel.None, ShareLevel.None, true, true), Token);
            added = Assert.Single(await theirs.ListCalendarsAsync(Token), item => item.OwnerAddress == User);
            Assert.Equal(CalendarAccess.ReadWrite, added.Access);
            Assert.True(added.Capabilities.HasFlag(CalendarCapabilities.WriteEvents | CalendarCapabilities.Unsubscribe));
            Assert.False(added.Capabilities.HasFlag(CalendarCapabilities.Sharing));
            var written = await theirs.CreateAsync(Event("From Paula") with { CollectionKey = added.Key }, Token);
            Assert.Equal(WriteOutcome.Applied, written.Outcome);
            Assert.Equal(WriteOutcome.Applied, (await theirs.DeleteAsync(written.Current!.Key, written.Current.Version!, Token)).Outcome);

            await theirs.Sharing.UnsubscribeAsync(added.Key, Token);
            Assert.DoesNotContain(await theirs.ListCalendarsAsync(Token), item => item.OwnerAddress == User);
            await sharing.RemoveGrantAsync(calendar.Key, Colleague, Token);
            Assert.Null(Assert.Single(await sharing.ListGrantsAsync(calendar.Key, Token)).Person);
        }
        finally
        {
            await mine.DeleteCalendarAsync(calendar.Key, Token);
        }

        NewObject Event(string title, string more = "")
        {
            var uid = Guid.CreateVersion7();
            return new(calendar.Key, $"{uid}", PayloadFormat.ICalendar, $"BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:-//Test//EN\r\nBEGIN:VEVENT\r\nUID:{uid}\r\nDTSTAMP:20270101T000000Z\r\n"
                + $"DTSTART:20270104T090000Z\r\nDTEND:20270104T100000Z\r\nSUMMARY:{title}\r\n{more}END:VEVENT\r\nEND:VCALENDAR\r\n");
        }
    }
}
