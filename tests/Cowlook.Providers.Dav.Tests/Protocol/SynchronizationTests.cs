using Cowlook.Core.Calendar;
using Cowlook.Core.Contacts;
using Cowlook.Core.Providers;
using Microsoft.AspNetCore.Http;
using NodaTime;
using Xunit;
using static Cowlook.Providers.Dav.Tests.Protocol.ScriptedServer;

namespace Cowlook.Providers.Dav.Tests.Protocol;

/// <summary>Both ways to find changes, against answers that real servers give only sometimes.</summary>
public sealed class SynchronizationTests : IAsyncLifetime
{
    private const string Principal = "/dav/me@example.org/";
    private const string Personal = Principal + "Calendar/personal/";

    private static readonly DateTimeOffset ServerTime = new(2026, 12, 27, 12, 0, 0, TimeSpan.Zero);

    private readonly MemoryCache _cache = new();
    private readonly Dictionary<string, (string Version, long ChangedAt)> _objects = [];
    private ScriptedServer _server = null!;
    private string _tag = "1";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _server = await StartAsync();
        _server.Handler = AnswerLikeSogo;
    }

    public ValueTask DisposeAsync() => _server.DisposeAsync();

    [Fact]
    public async Task Only_what_changed_is_fetched()
    {
        var old = ServerTime.ToUnixTimeSeconds() - 1_000;
        _tag = Text(old);
        _objects["a.ics"] = ("\"1\"", old);
        _objects["b.ics"] = ("\"1\"", old - 10);
        var calendars = _server.Open(DavDialect.Sogo).Calendars;
        Assert.Equal(2, (await _cache.SyncAsync(calendars, Personal)).Upserts.Count);

        // The marker is the same, so nothing is asked.
        _server.Requests.Clear();
        Assert.Empty((await _cache.SyncAsync(calendars, Personal, marker: _tag)).Upserts);
        Assert.Empty(_server.Requests);

        _tag = Text(old + 5);
        _objects["b.ics"] = ("\"2\"", old + 5);
        _objects.Add("c.ics", ("\"1\"", old + 5));
        _objects.Remove("a.ics");
        var changes = await _cache.SyncAsync(calendars, Personal, marker: _tag);
        Assert.Equal([Personal + "b.ics", Personal + "c.ics"], changes.Upserts.Order());
        Assert.Equal([Personal + "a.ics"], changes.Removed);
    }

    [Fact]
    public async Task A_recreated_object_with_its_old_version_is_noticed()
    {
        var old = ServerTime.ToUnixTimeSeconds() - 1_000;
        _tag = Text(old);
        _objects["a.ics"] = ("\"gcs00000000\"", old);
        _objects["b.ics"] = ("\"gcs00000000\"", old - 5);
        var calendars = _server.Open(DavDialect.Sogo).Calendars;
        await _cache.SyncAsync(calendars, Personal);

        _tag = Text(old + 9);
        _objects["b.ics"] = ("\"gcs00000000\"", old + 9);
        Assert.Contains(Personal + "b.ics", (await _cache.SyncAsync(calendars, Personal, marker: _tag)).Upserts);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(2, true)]
    [InlineData(3, false)]
    public async Task A_tag_that_is_only_seconds_old_is_checked_again(int age, bool isChecked)
    {
        _tag = Text(ServerTime.ToUnixTimeSeconds() - age);
        _objects["a.ics"] = ("\"1\"", ServerTime.ToUnixTimeSeconds() - 100);
        var calendars = _server.Open(DavDialect.Sogo).Calendars;
        await _cache.SyncAsync(calendars, Personal);
        _server.Requests.Clear();
        await _cache.SyncAsync(calendars, Personal, marker: _tag);
        Assert.Equal(isChecked, !_server.Requests.IsEmpty);
    }

    [Fact]
    public async Task An_interrupted_pass_is_repeated()
    {
        for (var index = 0; index < 5; index++)
        {
            _objects[$"{index}.ics"] = ("\"1\"", 0);
        }

        var calendars = _server.Open(DavDialect.Sogo, options => options with { MultigetBatchSize = 2 }).Calendars;
        var reports = 0;
        _server.Handler = (context, body) => context.Request.Method == "REPORT" && ++reports == 2 ? Reply(context, 500) : AnswerLikeSogo(context, body);
        await Assert.ThrowsAsync<ProviderException>(() => _cache.SyncAsync(calendars, Personal));
        Assert.Equal(2, _cache.Objects.Count);
        Assert.Null(_cache.Checkpoint);

        _server.Handler = AnswerLikeSogo;
        Assert.Equal(3, (await _cache.SyncAsync(calendars, Personal)).Upserts.Count);
        Assert.NotNull(_cache.Checkpoint);
    }

    [Fact]
    public async Task What_a_multiget_leaves_out_is_not_taken_for_deleted()
    {
        _objects["a.ics"] = ("\"1\"", 0);
        _objects["b.ics"] = ("\"1\"", 0);
        _server.Handler = (context, body) => context.Request.Method == "REPORT"
            ? ReplyMultistatus(context, Data("a.ics", "\"1\""), Missing(Personal + "b.ics"), Resource("https://evil.example/x.ics", "<d:getetag>1</d:getetag>"))
            : AnswerLikeSogo(context, body);
        _objects["silent.ics"] = ("\"1\"", 0);
        var changes = await _cache.SyncAsync(_server.Open(DavDialect.Sogo).Calendars, Personal);
        Assert.Equal([Personal + "a.ics", Personal + "silent.ics"], changes.Upserts.Order());
        Assert.Equal([Personal + "b.ics"], changes.Removed);
    }

    [Fact]
    public async Task Change_tokens_are_followed_until_the_list_is_complete()
    {
        var tokens = new List<string>();
        AnswerGeneric((context, body) =>
        {
            var token = Between(body, "<d:sync-token>", "</d:sync-token>") ?? Between(body, "<sync-token>", "</sync-token>") ?? "";
            tokens.Add(token);
            return token switch
            {
                "" => Sync(context, "t1", Version("a.ics", "\"1\""), Version("b.ics", "\"1\""),
                    $"<d:response><d:href>{Generic}</d:href><d:status>HTTP/1.1 507 Insufficient Storage</d:status></d:response>"),
                "t1" => Sync(context, "t2", Version("c.ics", "\"1\""), $"<d:response><d:href>{Generic}sub/</d:href><d:status>HTTP/1.1 200 OK</d:status></d:response>"),
                "t2" => Sync(context, "t3", Version("a.ics", "\"2\""), Missing(Generic + "b.ics"), Missing(Generic + "never-seen.ics")),
                _ => Sync(context, token)
            };
        });
        var calendars = _server.Open(DavDialect.Generic).Calendars;
        Assert.Equal(3, (await _cache.SyncAsync(calendars, Generic)).Upserts.Count);
        var changes = await _cache.SyncAsync(calendars, Generic);
        Assert.Equal(([Generic + "a.ics"], [Generic + "b.ics"]), (changes.Upserts.ToArray(), changes.Removed.ToArray()), Comparer);
        await _cache.SyncAsync(calendars, Generic);
        Assert.Equal(["", "t1", "t2", "t3"], tokens);
    }

    [Theory]
    [InlineData(403)]
    [InlineData(409)]
    [InlineData(412)]
    [InlineData(410)]
    public async Task An_expired_token_causes_one_full_comparison(int status)
    {
        var isExpired = false;
        AnswerGeneric((context, body) => isExpired && body.Contains("t1", StringComparison.Ordinal)
            ? Reply(context, status, "<d:error xmlns:d=\"DAV:\"><d:valid-sync-token/></d:error>")
            : isExpired ? Sync(context, "t9", Version("a.ics", "\"1\"")) : Sync(context, "t1", Version("a.ics", "\"1\""), Version("b.ics", "\"1\"")));
        var calendars = _server.Open(DavDialect.Generic).Calendars;
        await _cache.SyncAsync(calendars, Generic);
        isExpired = true;
        if (status == 410)
        {
            // Gone means the collection, not the token.
            await Assert.ThrowsAsync<ProviderException>(() => _cache.SyncAsync(calendars, Generic));
            return;
        }

        var changes = await _cache.SyncAsync(calendars, Generic);
        Assert.Empty(changes.Upserts);
        Assert.Equal([Generic + "b.ics"], changes.Removed);
        Assert.EndsWith("t9", _cache.Checkpoint!.Payload, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_server_without_reports_is_compared_and_read_one_by_one()
    {
        AnswerGeneric((context, _) => Reply(context, 501), (context, _) => context.Request.Method switch
        {
            "PROPFIND" => ReplyMultistatus(context, Resource(Generic, "<d:resourcetype><d:collection/></d:resourcetype><cs:getctag>x</cs:getctag>"), Version("a.ics", "\"7\"")),
            "GET" => Reply(context, 200, Event("a.ics"), ("ETag", "\"7\"")),
            _ => Reply(context, 501)
        });
        var calendars = _server.Open(DavDialect.Generic).Calendars;
        Assert.Equal([Generic + "a.ics"], (await _cache.SyncAsync(calendars, Generic)).Upserts);
        Assert.Equal("\"7\"", _cache.Objects.Values.Single().Version);
        Assert.Equal("tag:x", _cache.Checkpoint!.Payload);
        Assert.Empty((await _cache.SyncAsync(calendars, Generic, marker: "x")).Upserts);
    }

    [Fact]
    public async Task A_home_that_moved_is_looked_for_again()
    {
        var home = "/dav/old/";
        _server.Handler = (context, body) => context.Request.Path == "/dav/"
            ? ReplyMultistatus(context, Resource("/dav/", $"<c:calendar-home-set><d:href>{home}</d:href></c:calendar-home-set>"))
            : context.Request.Path == home ? ReplyMultistatus(context, Resource(home + "work/", "<d:resourcetype><c:calendar/></d:resourcetype>")) : Reply(context, 404);
        var calendars = _server.Open(DavDialect.Generic).Calendars;
        Assert.Equal("/dav/old/work/", Assert.Single(await calendars.ListCalendarsAsync(Token)).Key);
        home = "/dav/new/";
        await Assert.ThrowsAsync<ProviderException>(() => calendars.ListCalendarsAsync(Token));
        Assert.Equal("/dav/new/work/", Assert.Single(await calendars.ListCalendarsAsync(Token)).Key);
    }

    [Fact]
    public async Task A_deleted_collection_is_not_an_empty_one()
    {
        var calendars = _server.Open(DavDialect.Sogo).Calendars;
        _objects["a.ics"] = ("\"1\"", 0);
        await _cache.SyncAsync(calendars, Personal);
        _server.Handler = (context, _) => Reply(context, 404);
        Assert.Equal(ProviderErrorKind.NotFound, (await Assert.ThrowsAsync<ProviderException>(() => _cache.SyncAsync(calendars, Personal))).Kind);
        Assert.Single(_cache.Objects);
    }

    [Fact]
    public async Task A_directory_that_is_too_large_is_not_copied()
    {
        const string Book = Principal + "Contacts/example.org/";
        _server.Handler = (context, body) => body.Contains("calendar-user-address-set", StringComparison.Ordinal)
            ? AnswerLikeSogo(context, body)
            : ReplyMultistatus(context, [Resource(Book, "<d:resourcetype><d:collection/><card:addressbook/><card:directory/></d:resourcetype>"),
                .. Enumerable.Range(0, 5_001).Select(index => Resource($"{Book}{index}@example.org", "<d:getetag>hash1</d:getetag>"))]);
        var failure = await Assert.ThrowsAsync<ProviderException>(() => _cache.SyncAsync(_server.Open(DavDialect.Sogo).Contacts, Book));
        Assert.Equal(ProviderErrorKind.LimitExceeded, failure.Kind);
    }

    [Fact]
    public async Task Collections_are_described()
    {
        const string All = "<d:privilege><d:read/></d:privilege><d:privilege><d:write-content/></d:privilege>";
        string Calendar(string name, string extra, string owner = Principal) => Resource($"{Principal}Calendar/{name}/",
            $"<d:resourcetype><d:collection/><c:calendar/>{(name == "web" ? "<cs:subscribed/>" : "")}</d:resourcetype><d:displayname>{name}</d:displayname><d:owner><d:href>{owner}</d:href></d:owner>{extra}");
        _server.Handler = (context, body) => body.Contains("calendar-user-address-set", StringComparison.Ordinal) ? AnswerLikeSogo(context, body)
            : context.Request.Path.Value!.EndsWith("/Contacts/", StringComparison.Ordinal)
            ? ReplyMultistatus(context,
                Resource(Principal + "Contacts/collected/", $"<d:resourcetype><card:addressbook/></d:resourcetype><d:current-user-privilege-set>{All}</d:current-user-privilege-set>"),
                Resource(Principal + "Contacts/example.org/", "<d:resourcetype><card:addressbook/><card:directory/></d:resourcetype><d:current-user-privilege-set><d:privilege><d:all/></d:privilege></d:current-user-privilege-set>"))
            : ReplyMultistatus(context,
                Calendar("personal", $"<a:calendar-color>#aabbccff</a:calendar-color><cs:getctag>5</cs:getctag><d:current-user-privilege-set>{All}</d:current-user-privilege-set>"),
                Calendar("team", $"<d:current-user-privilege-set>{All}</d:current-user-privilege-set>", "/dav/boss%40example.org/"),
                Calendar("read", "<d:current-user-privilege-set><d:privilege><d:read/></d:privilege></d:current-user-privilege-set>", "/dav/boss@example.org/"),
                Calendar("web", $"<c:supported-calendar-component-set><c:comp name=\"VEVENT\"/></c:supported-calendar-component-set><d:current-user-privilege-set>{All}</d:current-user-privilege-set>"),
                Calendar("journal", "<c:supported-calendar-component-set><c:comp name=\"VJOURNAL\"/></c:supported-calendar-component-set>"),
                Resource(Principal + "Calendar/personal.ics", "<d:resourcetype/>"),
                Resource("/dav/somebody@example.org/Calendar/personal/", "<d:resourcetype><c:calendar/></d:resourcetype>"));
        var providers = _server.Open(DavDialect.Sogo);
        var calendars = (await providers.Calendars.ListCalendarsAsync(Token)).ToDictionary(item => item.Name);
        Assert.Equal(["personal", "read", "team", "web"], calendars.Keys.Order());
        Assert.Equal(("#AABBCC", CalendarAccess.Owner, "5", "me@example.org"), (calendars["personal"].Color, calendars["personal"].Access, calendars["personal"].ChangeMarker, calendars["personal"].OwnerAddress));
        Assert.Equal((CalendarAccess.ReadWrite, CalendarKind.SharedWithMe, "boss@example.org"), (calendars["team"].Access, calendars["team"].Kind, calendars["team"].OwnerAddress));
        Assert.False(calendars["team"].Capabilities.HasFlag(CalendarCapabilities.Attendees));
        Assert.Equal((CalendarAccess.ReadOnly, CalendarCapabilities.Unsubscribe), (calendars["read"].Access, calendars["read"].Capabilities));
        Assert.Equal((CalendarKind.Subscription, CalendarContents.Events), (calendars["web"].Kind, calendars["web"].Contents));

        var books = await providers.Contacts.ListAddressBooksAsync(Token);
        Assert.Equal([(AddressBookKind.Collected, true), (AddressBookKind.Directory, false)], books.Select(book => (book.Kind, book.IsWritable)));
    }

    [Fact]
    public async Task Whether_a_calendar_makes_its_owner_busy_is_read_and_changed()
    {
        const string All = "<d:privilege><d:read/></d:privilege><d:privilege><d:write-content/></d:privilege>";
        var (state, change) = ("<c:opaque/>", "");
        string Calendar(string name, string extra, string owner = Principal) => Resource($"{Principal}Calendar/{name}/",
            $"<d:resourcetype><d:collection/><c:calendar/></d:resourcetype><d:displayname>{name}</d:displayname><d:owner><d:href>{owner}</d:href></d:owner><d:current-user-privilege-set>{All}</d:current-user-privilege-set>{extra}");
        _server.Handler = (context, body) =>
        {
            if (context.Request.Method == "PROPPATCH")
            {
                (change, state) = (body, "<c:transparent/>");
                return ReplyMultistatus(context, Resource(Personal, "<c:schedule-calendar-transp/>"));
            }

            return body.Contains("calendar-user-address-set", StringComparison.Ordinal) ? AnswerLikeSogo(context, body)
                : ReplyMultistatus(context, Calendar("personal", $"<c:schedule-calendar-transp>{state}</c:schedule-calendar-transp>"), Calendar("old", ""),
                    Calendar("team", "<c:schedule-calendar-transp><c:opaque/></c:schedule-calendar-transp>", "/dav/boss%40example.org/"));
        };
        var calendars = _server.Open(DavDialect.Sogo).Calendars;
        var choices = (await calendars.ListCalendarsAsync(Token)).ToDictionary(item => item.Name, item => item.Capabilities & (CalendarCapabilities.BusyChoice | CalendarCapabilities.LeftOutOfBusy));
        Assert.Equal((CalendarCapabilities.BusyChoice, CalendarCapabilities.None, CalendarCapabilities.None), (choices["personal"], choices["old"], choices["team"]));

        var changed = await calendars.UpdateCalendarAsync(Personal, new(null, null, MakesBusy: false), Token);
        Assert.True(changed.Capabilities.HasFlag(CalendarCapabilities.BusyChoice | CalendarCapabilities.LeftOutOfBusy));
        Assert.Contains("transparent", change, StringComparison.Ordinal);
        Assert.DoesNotContain("displayname", change, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Busy_times_are_read_as_the_server_writes_them()
    {
        var question = "";
        _server.Handler = (context, body) =>
        {
            question = $"{context.Request.Method} {context.Request.Path} {context.Request.ContentType}\n{body}";
            return Reply(context, 200, """
                <?xml version="1.0" encoding="utf-8"?><n1:schedule-response xmlns:n1="urn:ietf:params:xml:ns:caldav"><n1:response><n1:recipient>mailto:Ann@example.org</n1:recipient>
                <n1:request-status>2.0;Success</n1:request-status><n1:calendar-data>BEGIN:VCALENDAR
                METHOD:REPLY
                BEGIN:VFREEBUSY
                FREEBUSY;FBTYPE=BUSY:20270102T000000Z/20270103T235959Z
                FREEBUSY;FBTYPE=BUSY:20261229T090000Z/20261229T103000Z,20261230T090000Z/PT1H
                FREEBUSY;FBTYPE=FREE:20261231T090000Z/20261231T103000Z
                FREEBUSY:nonsense
                END:VFREEBUSY
                END:VCALENDAR</n1:calendar-data></n1:response>
                <n1:response><n1:recipient>mailto:ben@example.org</n1:recipient><n1:request-status>3.7;Invalid Calendar User</n1:request-status></n1:response></n1:schedule-response>
                """.ReplaceLineEndings("\n").Replace("                ", "", StringComparison.Ordinal));
        };
        var window = new Interval(Instant.FromUtc(2026, 12, 28, 0, 0), Instant.FromUtc(2027, 1, 10, 0, 0));
        var people = await _server.Open(DavDialect.Sogo).Calendars.Sharing!.ListBusyAsync(["ann@example.org", "ben@example.org", "cat@example.org"], window, Token);
        Assert.Equal(["ann@example.org", "ben@example.org", "cat@example.org"], people.Select(person => person.Address));
        Assert.Equal([new(Instant.FromUtc(2026, 12, 29, 9, 0), Instant.FromUtc(2026, 12, 29, 10, 30)), new(Instant.FromUtc(2026, 12, 30, 9, 0), Instant.FromUtc(2026, 12, 30, 10, 0))], people[0].Busy);
        Assert.Equal([new LocalDate(2027, 1, 2), new LocalDate(2027, 1, 3)], people[0].BusyDays);
        Assert.All(people.Skip(1), person => Assert.Null(person.Busy));
        Assert.StartsWith($"POST {Principal}Calendar/personal/ text/calendar", Uri.UnescapeDataString(question).Replace(Uri.UnescapeDataString(Principal), Principal, StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.Contains("DTSTART:20261228T000000Z\r\nDTEND:20270110T000000Z\r\nORGANIZER:mailto:me@example.org\r\nATTENDEE:mailto:ann@example.org\r\n", question, StringComparison.Ordinal);
        await Assert.ThrowsAsync<ArgumentException>(() => _server.Open(DavDialect.Sogo).Calendars.Sharing!.ListBusyAsync(["ann@example.org\r\nX:1"], window, Token));
    }

    [Fact]
    public async Task A_room_that_is_taken_is_told_in_the_words_of_the_server()
    {
        _server.Handler = (context, body) => (context.Request.Method, context.Request.Path.Value) switch
        {
            ("PUT", _) => Reply(context, 409, "<?xml version=\"1.0\"?><D:error xmlns:D=\"DAV:\">{&quot;reject&quot;:&quot;Maximum number of simultaneous bookings (1) reached for resource \\&quot;Room 1\\&quot;.&quot;}</D:error>"),
            ("GET", _) => Reply(context, 404),
            ("REPORT", _) => ReplyMultistatus(context),
            _ => AnswerLikeSogo(context, body)
        };
        var failure = await Assert.ThrowsAsync<ProviderException>(() => _server.Open(DavDialect.Sogo).Calendars.CreateAsync(
            new(Personal, "new", PayloadFormat.ICalendar, Event("new")), Token));
        Assert.Equal((ProviderErrorKind.PermissionDenied, "HTTP 409: Maximum number of simultaneous bookings (1) reached for resource \"Room 1\"."), (failure.Kind, failure.Diagnostic));
    }

    [Fact]
    public async Task Somebody_who_cannot_be_invited_is_named()
    {
        _server.Handler = (context, body) => (context.Request.Method, context.Request.Path.Value) switch
        {
            ("PUT", _) => Reply(context, 409, "<?xml version=\"1.0\"?><D:error xmlns:D=\"DAV:\">Cannot access resource: \"Room 1\"</D:error>"),
            ("GET", _) => Reply(context, 404),
            ("REPORT", _) => ReplyMultistatus(context),
            _ => AnswerLikeSogo(context, body)
        };
        var failure = await Assert.ThrowsAsync<ProviderException>(() => _server.Open(DavDialect.Sogo).Calendars.CreateAsync(
            new(Personal, "new", PayloadFormat.ICalendar, Event("new")), Token));
        Assert.Equal((ProviderErrorKind.PermissionDenied, "HTTP 409: Cannot access resource: \"Room 1\""), (failure.Kind, failure.Diagnostic));
    }

    [Theory]
    [InlineData("/dav/other@example.org/Calendar/personal/")]
    [InlineData("/dav/me@example.org/Calendar/")]
    [InlineData("/dav/me@example.org/Calendar/personal")]
    [InlineData("/dav/me@example.org/Calendar/personal/deeper/")]
    [InlineData("/dav/me@example.org/Calendar/../../other@example.org/")]
    [InlineData("/dav/me%40example.org/Calendar/personal/")]
    [InlineData("https://evil.example/")]
    public async Task A_key_of_somebody_else_never_reaches_the_server(string key)
    {
        var calendars = _server.Open(DavDialect.Sogo).Calendars;
        var item = new RemoteObject(key + "a.ics", "\"1\"", PayloadFormat.ICalendar, Event("a"));
        Func<Task>[] actions =
        [
            () => _cache.SyncAsync(calendars, key),
            () => calendars.FetchAsync(key, [key + "a.ics"], Token),
            () => calendars.CreateAsync(new(key, "a", PayloadFormat.ICalendar, item.Raw), Token),
            () => calendars.UpdateAsync(item, Token),
            () => calendars.DeleteAsync(item.Key, item.Version!, Token),
            () => calendars.UpdateCalendarAsync(key, new("x", null), Token),
            () => calendars.DeleteCalendarAsync(key, Token),
            () => calendars.QueryRangeAsync(key, new(Instant.MinValue, Instant.MaxValue), CalendarContents.Events, Token)
        ];
        foreach (var action in actions)
        {
            Assert.Equal(ProviderErrorKind.NotFound, (await Assert.ThrowsAsync<ProviderException>(action)).Kind);
        }

        Assert.All(_server.Requests, request => Assert.Equal(Principal, request.Path));
    }

    [Theory]
    [InlineData("METHOD:REQUEST", "UID:1|DTSTART:20270104T090000Z")]
    [InlineData("X-A:1", "UID:1|DTSTART:20270104T090000")]
    [InlineData("X-A:1", "UID:1")]
    [InlineData("X-A:1", "DTSTART:20270104T090000Z")]
    [InlineData("X-A:1", "UID:1|DTSTART:20270104T090000Z|END:VEVENT|BEGIN:VEVENT|UID:2|DTSTART:20270104T090000Z")]
    public async Task An_object_the_server_would_misread_is_not_sent(string property, string lines)
    {
        var raw = Samples.Calendar([property, "BEGIN:VEVENT", .. lines.Split('|'), "END:VEVENT"]);
        var failure = await Assert.ThrowsAsync<ProviderException>(() =>
            _server.Open(DavDialect.Sogo).Calendars.CreateAsync(new(Personal, "a", PayloadFormat.ICalendar, raw), Token));
        Assert.Equal(ProviderErrorKind.Rejected, failure.Kind);
        Assert.DoesNotContain(_server.Requests, request => request.Method == "PUT");
    }

    [Fact]
    public async Task Contacts_SOGo_would_damage_are_not_sent()
    {
        var contacts = _server.Open(DavDialect.Sogo).Contacts;
        foreach (var raw in new[] { "BEGIN:VCARD\r\nVERSION:4.0\r\nUID:1\r\nFN:A\r\nEND:VCARD\r\n", "BEGIN:VCARD\r\nVERSION:3.0\r\nFN:A\r\nEND:VCARD\r\n", "nonsense" })
        {
            Assert.Equal(ProviderErrorKind.Rejected, (await Assert.ThrowsAsync<ProviderException>(() =>
                contacts.CreateAsync(new(Principal + "Contacts/personal/", "a", PayloadFormat.VCard, raw), Token))).Kind);
        }

        Assert.Equal(ProviderErrorKind.LimitExceeded, (await Assert.ThrowsAsync<ProviderException>(() =>
            _server.Open(DavDialect.Sogo, options => options with { MaxObjectBytes = 50 }).Contacts.CreateAsync(
                new(Principal + "Contacts/personal/", "a", PayloadFormat.VCard, new string('x', 51)), Token))).Kind);
    }

    [Fact]
    public async Task An_object_is_never_replaced_without_its_version()
    {
        var calendars = _server.Open(DavDialect.Sogo).Calendars;
        foreach (var version in new[] { null, "", "*" })
        {
            await Assert.ThrowsAsync<ArgumentException>(() => calendars.UpdateAsync(new(Personal + "a.ics", version, PayloadFormat.ICalendar, Event("a")), Token));
        }
    }

    // A collection of the generic dialect.
    private const string Generic = "/dav/home/work/";

    private static readonly IEqualityComparer<(string[], string[])> Comparer = EqualityComparer<(string[], string[])>.Create(
        (left, right) => left.Item1.SequenceEqual(right.Item1) && left.Item2.SequenceEqual(right.Item2), _ => 0);

    private void AnswerGeneric(Func<HttpContext, string, Task> sync, Func<HttpContext, string, Task>? rest = null) => _server.Handler = (context, body) =>
        context.Request.Path == "/dav/" ? ReplyMultistatus(context, Resource("/dav/", "<c:calendar-home-set><d:href>/dav/home/</d:href></c:calendar-home-set>"))
        : body.Contains("sync-collection", StringComparison.Ordinal) ? sync(context, body)
        : rest is not null ? rest(context, body)
        : ReplyMultistatus(context, [.. Hrefs(body).Select(href => Resource(href, $"<d:getetag>\"1\"</d:getetag><c:calendar-data>{Event(href)}</c:calendar-data>"))]);

    private static Task Sync(HttpContext context, string token, params string[] responses) =>
        ReplyMultistatus(context, [.. responses, $"<d:sync-token>{token}</d:sync-token>"]);

    private static string Text(long seconds) => seconds.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static string Version(string name, string version) => Resource(Generic + name, $"<d:getetag>{version}</d:getetag>");

    private Task AnswerLikeSogo(HttpContext context, string body)
    {
        context.Response.Headers.Date = ServerTime.ToString("R");
        var name = context.Request.Path.Value!.Split('/')[^1];
        if (body.Contains("calendar-user-address-set", StringComparison.Ordinal))
        {
            return ReplyMultistatus(context, Resource(Principal, "<c:calendar-user-address-set><d:href>mailto:me@example.org</d:href></c:calendar-user-address-set>"));
        }

        return context.Request.Method switch
        {
            "PROPFIND" => ReplyMultistatus(context, [Resource(Personal, $"<d:resourcetype><d:collection/></d:resourcetype><cs:getctag>{_tag}</cs:getctag>"),
                .. _objects.Select(item => Resource(Personal + item.Key,
                    $"<d:resourcetype/><d:getetag>{item.Value.Version}</d:getetag><d:getlastmodified>{DateTimeOffset.FromUnixTimeSeconds(item.Value.ChangedAt):R}</d:getlastmodified>"))]),
            "REPORT" => ReplyMultistatus(context, [.. Hrefs(body).Select(href => href.Split('/')[^1])
                .Select(item => _objects.TryGetValue(item, out var known) ? Data(item, known.Version) : Missing(Personal + item))]),
            "GET" when _objects.TryGetValue(name, out var found) => Reply(context, 200, Event(name), ("ETag", found.Version)),
            _ => Reply(context, 404)
        };
    }

    private static string Data(string name, string version) =>
        Resource(Personal + name, $"<d:getetag>{version}</d:getetag><c:calendar-data>{Event(name)}</c:calendar-data>");

    private static string Event(string name) => Samples.Event("DTSTART:20270104T090000Z", "SUMMARY:" + name.Split('/')[^1]);

    private static IEnumerable<string> Hrefs(string body) =>
        System.Xml.Linq.XElement.Parse(body).Elements("{DAV:}href").Select(element => element.Value);

    private static string? Between(string text, string start, string end)
    {
        var from = text.IndexOf(start, StringComparison.Ordinal);
        return from < 0 ? null : text[(from + start.Length)..text.IndexOf(end, from, StringComparison.Ordinal)];
    }
}
