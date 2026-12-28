using System.Xml.Linq;
using Cowlook.Core.Calendar;
using Cowlook.Core.Contacts;
using Cowlook.Core.Providers;
using Cowlook.Providers.Dav.Contacts;
using Cowlook.Providers.Dav.Protocol;
using NodaTime;
using Xunit;

namespace Cowlook.Providers.Dav.Tests.Servers;

/// <summary>
/// What every server has to do for the providers. Each run works in collections of its own and deletes them.
/// </summary>
internal sealed class ServerContract(TestServer server, string address, string password)
{
    private static readonly string[] SeriesZones = ["Europe/Berlin", "Australia/Lord_Howe", "America/New_York"];

    private readonly IGroupwareProviders _providers = server.Open(address, password);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private ICalendarProvider Calendars => _providers.Calendars;

    public async Task CalendarsAreManagedAsync()
    {
        var created = await Calendars.CreateCalendarAsync(new(Guid.NewGuid(), "cowlook ä & <b>", "#336699", CalendarContents.Events | CalendarContents.Tasks), Token);
        try
        {
            Assert.Equal(("cowlook ä & <b>", "#336699", CalendarAccess.Owner, CalendarKind.Own), (created.Name, created.Color, created.Access, created.Kind));
            Assert.Equal(CalendarContents.Events | CalendarContents.Tasks, created.Contents);
            Assert.True(created.Capabilities.HasFlag(CalendarCapabilities.WriteEvents | CalendarCapabilities.ManageCalendar));

            // A repeated request changes nothing.
            var id = Guid.Parse(created.Key.TrimEnd('/').Split('/')[^1]);
            Assert.Equal(created.Key, (await Calendars.CreateCalendarAsync(new(id, "other", null, CalendarContents.Events), Token)).Key);

            var changed = await Calendars.UpdateCalendarAsync(created.Key, new("cowlook renamed", "#AA0000"), Token);
            Assert.Equal(("cowlook renamed", "#AA0000"), (changed.Name, changed.Color));
            Assert.Contains(await Calendars.ListCalendarsAsync(Token), item => item.Key == created.Key && item.Name == "cowlook renamed");
        }
        finally
        {
            await Calendars.DeleteCalendarAsync(created.Key, CancellationToken.None);
        }

        Assert.DoesNotContain(await Calendars.ListCalendarsAsync(Token), item => item.Key == created.Key);
        await Calendars.DeleteCalendarAsync(created.Key, Token);
    }

    public Task EventsAreWrittenWithPreconditionsAsync() => InCalendarAsync(async calendar =>
    {
        var id = Guid.NewGuid().ToString("D");
        var raw = Samples.Editor.CreateEvent(Draft(id, "First"), Samples.Context);
        var created = await Calendars.CreateAsync(new(calendar.Key, id, PayloadFormat.ICalendar, raw), Token);
        Assert.Equal(WriteOutcome.Applied, created.Outcome);
        Assert.Equal("First", Samples.ReadEvent(created.Current!.Raw).Title);
        Assert.Equal("2027-03-22T09:00+01:00", Samples.Format(Samples.ReadEvent(created.Current.Raw).Start));

        // What was read back is what the server holds.
        var fetched = await Calendars.FetchAsync(calendar.Key, [created.Current.Key, calendar.Key + "missing.ics"], Token);
        Assert.Equal(created.Current, Assert.Single(fetched.Objects));
        Assert.Equal([calendar.Key + "missing.ics"], fetched.MissingKeys);

        var repeated = await Calendars.CreateAsync(new(calendar.Key, id, PayloadFormat.ICalendar,
            Samples.Editor.CreateEvent(Draft(id, "Second"), Samples.Context)), Token);
        Assert.Equal((WriteOutcome.AlreadyExists, "First"), (repeated.Outcome, Samples.ReadEvent(repeated.Current!.Raw).Title));

        var edited = created.Current with { Raw = Samples.Editor.UpdateEvent(created.Current.Raw, new() { Title = "Changed" }, ExceptionHandling.Fail, Samples.Context) };
        var updated = await Calendars.UpdateAsync(edited, Token);
        Assert.Equal((WriteOutcome.Applied, "Changed"), (updated.Outcome, Samples.ReadEvent(updated.Current!.Raw).Title));
        Assert.NotEqual(created.Current.Version, updated.Current.Version);

        var stale = await Calendars.UpdateAsync(edited, Token);
        Assert.Equal((WriteOutcome.Conflict, updated.Current), (stale.Outcome, stale.Current));
        var staleDelete = await Calendars.DeleteAsync(created.Current.Key, created.Current.Version!, Token);
        Assert.Equal((WriteOutcome.Conflict, updated.Current), (staleDelete.Outcome, staleDelete.Current));

        Assert.Equal(WriteOutcome.Applied, (await Calendars.DeleteAsync(updated.Current.Key, updated.Current.Version!, Token)).Outcome);
        Assert.Equal(WriteOutcome.Gone, (await Calendars.DeleteAsync(updated.Current.Key, updated.Current.Version!, Token)).Outcome);
        Assert.Equal(WriteOutcome.Gone, (await Calendars.UpdateAsync(updated.Current, Token)).Outcome);
        Assert.Empty((await Calendars.FetchAsync(calendar.Key, [updated.Current.Key], Token)).Objects);
    });

    public Task ResourcesAreMovedAsync() => InCalendarAsync(source => InCalendarAsync(async target =>
    {
        // Other programs name a resource differently from its UID, and SOGo then gives it another name at its new place.
        foreach (var name in new[] { Guid.NewGuid().ToString("D"), "other-name" })
        {
            var uid = name == "other-name" ? Guid.NewGuid().ToString("D") : name;
            var created = await Calendars.CreateAsync(new(source.Key, name, PayloadFormat.ICalendar, Samples.Editor.CreateEvent(Draft(uid, "Wanderer"), Samples.Context)), Token);
            var moved = await Calendars.MoveAsync(created.Current!, target.Key, Token);
            Assert.Equal((WriteOutcome.Applied, uid), (moved.Outcome, Samples.ReadEvent(moved.Current!.Raw).Uid));
            Assert.StartsWith(target.Key, moved.Current.Key, StringComparison.Ordinal);
            Assert.Equal([created.Current!.Key], (await Calendars.FetchAsync(source.Key, [created.Current.Key], Token)).MissingKeys);
            Assert.Equal(moved.Current.Version, Assert.Single((await Calendars.FetchAsync(target.Key, [moved.Current.Key], Token)).Objects).Version);
            Assert.Equal(WriteOutcome.Gone, (await Calendars.MoveAsync(created.Current, target.Key, Token)).Outcome);
        }
    }));

    public Task ChangesAreFoundAsync() => InCalendarAsync(async calendar =>
    {
        var cache = new MemoryCache();
        var names = Enumerable.Range(0, 7).Select(index => $"{index}-{Guid.NewGuid():D}").ToArray();
        await Task.WhenAll(names.Select(name => Calendars.CreateAsync(new(calendar.Key, name, PayloadFormat.ICalendar,
            Samples.Editor.CreateEvent(Draft(name, name), Samples.Context)), Token)));
        var first = await cache.SyncAsync(Calendars, calendar.Key);
        Assert.Equal((7, 0), (first.Upserts.Count, first.Removed.Count));

        // Beyond the seconds in which a tag is uncertain a pass finds nothing. The clock of a WSL machine can step back by two seconds.
        await Task.Delay(TimeSpan.FromSeconds(8), Token);
        await cache.SyncAsync(Calendars, calendar.Key);
        var marker = (await Calendars.ListCalendarsAsync(Token)).Single(item => item.Key == calendar.Key).ChangeMarker;
        Assert.NotNull(marker);
        var quiet = await cache.SyncAsync(Calendars, calendar.Key, marker);
        Assert.Equal((0, 0), (quiet.Upserts.Count, quiet.Removed.Count));

        // One is changed, one is deleted, and one is deleted and made again. SOGo gives that one its old version.
        var items = names.Select(name => cache.Objects.Values.Single(item => item.Key.EndsWith(name + ".ics", StringComparison.Ordinal))).ToArray();
        await Calendars.UpdateAsync(items[0] with
        {
            Raw = Samples.Editor.UpdateEvent(items[0].Raw, new() { Title = "Changed" }, ExceptionHandling.Fail, Samples.Context)
        }, Token);
        await Calendars.DeleteAsync(items[1].Key, items[1].Version!, Token);
        await Calendars.DeleteAsync(items[2].Key, items[2].Version!, Token);
        await Calendars.CreateAsync(new(calendar.Key, names[2], PayloadFormat.ICalendar, Samples.Editor.CreateEvent(Draft(names[2], "Again"), Samples.Context)), Token);

        var changes = await cache.SyncAsync(Calendars, calendar.Key);
        Assert.Contains(items[0].Key, changes.Upserts);
        Assert.Contains(items[2].Key, changes.Upserts);
        Assert.Equal([items[1].Key], changes.Removed);
        Assert.Equal(["Again", "Changed"], cache.Objects.Values.Select(item => Samples.ReadEvent(item.Raw).Title)
            .Where(title => !char.IsAsciiDigit(title[0])).Order());

        var everything = await cache.SyncAsync(Calendars, calendar.Key, compareAll: true);
        Assert.Empty(everything.Removed);
        Assert.Equal(6, cache.Objects.Count);
    });

    public Task RangesAreQueriedAsync() => InCalendarAsync(async calendar =>
    {
        var single = Guid.NewGuid().ToString("D");
        await Calendars.CreateAsync(new(calendar.Key, single, PayloadFormat.ICalendar, Samples.Editor.CreateEvent(Draft(single, "Series") with
        {
            Recurrence = new(new(RecurrencePatternType.Weekly, 1) { DaysOfWeek = [IsoDayOfWeek.Monday] }, new(null, 10))
        }, Samples.Context)), Token);
        var task = Guid.NewGuid().ToString("D");
        await Calendars.CreateAsync(new(calendar.Key, task, PayloadFormat.ICalendar, Samples.Editor.CreateTask(new()
        {
            Uid = task,
            Title = "Task",
            Due = Samples.In("Europe/Berlin", "2027-04-20T12:00")
        }, Samples.Context)), Token);

        var april = new Interval(Instant.FromUtc(2027, 4, 1, 0, 0), Instant.FromUtc(2027, 5, 1, 0, 0));
        var both = await Calendars.QueryRangeAsync(calendar.Key, april, CalendarContents.Events | CalendarContents.Tasks, Token);
        Assert.Equal(["Series", "Task"], both.Select(item => Samples.Parse(item.Raw).Main!.Title).Order());
        var years = new Interval(Instant.FromUtc(2029, 1, 1, 0, 0), Instant.FromUtc(2029, 2, 1, 0, 0));
        Assert.Empty(await Calendars.QueryRangeAsync(calendar.Key, years, CalendarContents.Events, Token));
    });

    public Task TasksAreWrittenAsync() => InCalendarAsync(async calendar =>
    {
        var id = Guid.NewGuid().ToString("D");
        var created = await Calendars.CreateAsync(new(calendar.Key, id, PayloadFormat.ICalendar, Samples.Editor.CreateTask(new()
        {
            Uid = id,
            Title = "Täglich",
            Description = "Notes, with; signs\\ and\nlines",
            Start = Samples.Day(2027, 1, 4),
            Due = Samples.Day(2027, 1, 5),
            Priority = 1,
            Categories = ["Home"],
            Reminders = [new(null, Duration.FromHours(-2), ReminderAnchor.End)],
            Recurrence = new(new(RecurrencePatternType.Daily, 1), new(null, 3))
        }, Samples.Context)), Token);
        var task = Samples.Parse(created.Current!.Raw).Tasks.Single();
        Assert.Equal(("Täglich", "Notes, with; signs\\ and\nlines", 1, TaskProgress.NotStarted), (task.Title, task.Description, task.Priority, task.Status));
        Assert.Equal((Samples.Day(2027, 1, 5), 3), (task.Due, task.Recurrence!.Range!.Count));

        var done = await Calendars.UpdateAsync(created.Current with
        {
            Raw = Samples.Editor.UpdateTaskOccurrence(created.Current.Raw, "20270105", new() { Status = TaskProgress.Completed }, Samples.Context)
        }, Token);
        Assert.Equal("False True False", string.Join(' ', Samples.Occurrences.Build(Samples.Parse(done.Current!.Raw), Samples.Window(2027, 2028), ExpansionLimits.Default)
            .Items.Select(item => ((CalendarTask)item.Item).IsCompleted)));
    });

    public Task SeriesSurviveTheServerAsync() => InCalendarAsync(async calendar =>
    {
        // Berlin and Lord Howe, an exception, an excluded date and a split, all with definitions made by cowlook.
        foreach (var zone in SeriesZones)
        {
            var id = Guid.NewGuid().ToString("D");
            var raw = Samples.Editor.CreateEvent(new()
            {
                Uid = id,
                Title = zone,
                Start = Samples.In(zone, "2027-03-15T09:00"),
                End = Samples.In(zone, "2027-03-15T10:00"),
                Recurrence = new(new(RecurrencePatternType.Weekly, 1) { DaysOfWeek = [IsoDayOfWeek.Monday] }, new(new(2027, 5, 31), null))
            }, Samples.Context);
            var keys = Build(raw).Select(item => item.Key!).ToList();
            raw = Samples.Editor.DeleteOccurrence(raw, keys[1], Samples.Context)!;
            raw = Samples.Editor.UpdateEventOccurrence(raw, keys[2], new() { Title = "moved", Times = (Samples.In(zone, "2027-03-30T15:00"), Samples.In(zone, "2027-03-30T16:00")) }, Samples.Context);
            var split = Samples.Editor.SplitEventSeries(raw, keys[5], id + "-2", new() { Title = "following" }, ExceptionHandling.Fail, Samples.Context);
            foreach (var (name, text) in new[] { (id, split.Original), (id + "-2", split.Following) })
            {
                var stored = await Calendars.CreateAsync(new(calendar.Key, name, PayloadFormat.ICalendar, text), Token);
                Assert.Equal(Build(text).Select(Describe), Build(stored.Current!.Raw).Select(Describe));
            }
        }

        static IReadOnlyList<Occurrence> Build(string raw) =>
            Samples.Occurrences.Build(Samples.Parse(raw), Samples.Window(2027, 2028), ExpansionLimits.Default).Items;
        static string Describe(Occurrence item) => $"{item.Key} {Samples.Format(item.Start)} {Samples.Format(item.End)} {item.Item.Title}";
    });

    public async Task ContactsAreWrittenAsync()
    {
        var session = server.OpenSession(address, password);
        var contacts = _providers.Contacts;
        var bookId = Guid.NewGuid();
        var path = (await contacts.CreateAddressBookAsync(bookId, "cowlook ä & test", Token)).Key;
        try
        {
            var book = Assert.Single(await contacts.ListAddressBooksAsync(Token), item => item.Key == path);
            Assert.Equal(("cowlook ä & test", true), (book.Name, book.IsWritable));

            // A repeated request finds it and leaves it alone.
            var again = await contacts.CreateAddressBookAsync(bookId, "other", Token);
            Assert.Equal((path, book.Name), (again.Key, again.Name));
            var editor = new ContactCardEditor();
            var parser = new ContactCardParser();
            var cache = new MemoryCache();
            var id = Guid.NewGuid().ToString("D");
            var draft = new ContactDraft
            {
                Uid = id,
                DisplayName = "Müller, Jörg",
                Name = new("Müller", "Jörg", null, "Dr.", null),
                Emails = [new("joerg@example.org", ContactValueUse.Work, true), new("j@example.org", Label: "Club")],
                Phones = [new("+49 170 1", PhoneKind.Mobile)],
                Addresses = [new("Quay 1\nBuilding B, left", "20457", "Hamburg", "HH", "Germany", "PO 5", "2nd floor", ContactValueUse.Work)],
                Birthday = new(null, 2, 29),
                Organization = new("ACME, Inc.", ["Tools"]),
                Note = "a\nb"
            };
            var created = await contacts.CreateAsync(new(path, id, PayloadFormat.VCard, editor.Create(draft, book.CardVersion, Samples.Now)), Token);
            Assert.Equal(WriteOutcome.Applied, created.Outcome);
            var contact = parser.Parse(created.Current!.Raw, ParseLimits.Stored).Contact!;
            Assert.Equal((draft.DisplayName, draft.Name, draft.Note), (contact.DisplayName, contact.Name, contact.Note));
            Assert.Equal(draft.Emails, contact.Emails);
            Assert.Equal(draft.Phones, contact.Phones);
            Assert.Equal(draft.Addresses, contact.Addresses);
            Assert.Equal(draft.Birthday, contact.Birthday);
            Assert.Single((await cache.SyncAsync(contacts, path)).Upserts);
            Assert.Equal(created.Current, cache.Objects.Values.Single());

            var updated = await contacts.UpdateAsync(created.Current with
            {
                Raw = editor.Update(created.Current.Raw, new() { JobTitle = "Engineer" }, Samples.Now)
            }, Token);
            Assert.Equal("Engineer", parser.Parse(updated.Current!.Raw, ParseLimits.Stored).Contact!.JobTitle);
            Assert.Equal(WriteOutcome.Conflict, (await contacts.UpdateAsync(created.Current, Token)).Outcome);
            Assert.Equal(WriteOutcome.Applied, (await contacts.DeleteAsync(updated.Current.Key, updated.Current.Version!, Token)).Outcome);
            Assert.Equal([created.Current.Key], (await cache.SyncAsync(contacts, path)).Removed);
        }
        finally
        {
            await session.SendAsync(new("DELETE", path), CancellationToken.None);
        }
    }

    public async Task InCalendarAsync(Func<RemoteCalendar, Task> test)
    {
        var calendar = await Calendars.CreateCalendarAsync(new(Guid.NewGuid(), "cowlook test", null, CalendarContents.Events | CalendarContents.Tasks), Token);
        try
        {
            await test(calendar);
        }
        finally
        {
            await Calendars.DeleteCalendarAsync(calendar.Key, CancellationToken.None);
        }
    }

    private static EventDraft Draft(string uid, string title) => new()
    {
        Uid = uid,
        Title = title,
        Start = Samples.In("Europe/Berlin", "2027-03-22T09:00"),
        End = Samples.In("Europe/Berlin", "2027-03-22T10:00")
    };
}
