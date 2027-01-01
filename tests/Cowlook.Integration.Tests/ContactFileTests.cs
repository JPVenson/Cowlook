using System.Text;
using Cowlook.Contracts;
using Xunit;

namespace Cowlook.Integration.Tests;

/// <summary>Address books and calendars as files, and files with contacts.</summary>
public sealed class ContactFileTests(CowlookServer server)
{
    private static readonly CowlookJsonContext Contract = CowlookJsonContext.Default;
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_contacts_of_an_attached_file_can_be_looked_at_first()
    {
        var builder = new MimeKit.BodyBuilder { TextBody = "My card" };
        builder.Attachments.Add("ann.vcf", Encoding.UTF8.GetBytes("BEGIN:VCARD\r\nVERSION:3.0\r\nUID:ann\r\nFN:Ann Pier\r\nN:Pier;Ann;;;\r\nORG:Harbour Ltd\r\nEMAIL:ann@example.org\r\nTEL:+49 40 1\r\nBDAY:1990-05-17\r\nEND:VCARD\r\n"), new("text", "vcard"));
        builder.Attachments.Add("notes.txt", "Nobody here"u8.ToArray(), new("text", "plain"));
        var letter = MailServer.Letter("Card");
        letter.Body = builder.ToMessageBody();
        var user = await TestUser.SignInAsync(server, letter);
        using var browser = user.OpenBrowser(server);
        var message = await ComposeCalls.FindFirstAsync(browser, "inbox");
        var files = (await ComposeCalls.GetAsync(browser, $"messages/{message.Id}/body", Contract.MessageBody)).Attachments;
        var people = await ComposeCalls.GetAsync(browser, $"messages/{message.Id}/parts/{files[0].PartId}/attached-contacts", Contract.AttachedContacts);
        var ann = Assert.Single(people.Items);
        Assert.Equal(("Ann Pier", "Harbour Ltd", "ann@example.org", "+49 40 1", new ContactBirthday(5, 17, 1990), 1),
            (ann.Summary.DisplayName, ann.Company, ann.Emails.Single().Address, ann.Phones.Single().Number, ann.Birthday, people.Total));
        using var refused = await browser.GetAsync($"api/v1/messages/{message.Id}/parts/{files[1].PartId}/attached-contacts", _token);
        await refused.AssertProblemAsync(422, ProblemCodes.NoContacts);
    }

    [Fact]
    public async Task The_contacts_of_a_file_are_there_once_with_their_lists_and_can_be_taken_elsewhere()
    {
        using var client = await GroupwareClient.OpenAsync(server);
        var book = (await client.GetAsync("address-books", Contract.AddressBookListResponse)).Items.Single();
        var file = "BEGIN:VCARD\nVERSION:3.0\nUID:crew\nX-ADDRESSBOOKSERVER-KIND:group\nFN:Crew\nX-ADDRESSBOOKSERVER-MEMBER:urn:uuid:ann\nX-ADDRESSBOOKSERVER-MEMBER:mailto:ben@example.org\nEND:VCARD\n"
            + "BEGIN:VCARD\nVERSION:4.0\nUID:ann\nFN:Ann Pier\nN:Pier;Ann;;;\nEMAIL;PREF=1:ann@example.org\nX-SHOE:39\nEND:VCARD\n"
            + "BEGIN:VCARD\nVERSION:2.1\nN;ENCODING=QUOTED-PRINTABLE;CHARSET=UTF-8:M=C3=BCller;J=C3=B6rg\nTEL;CELL:+49 1\nEND:VCARD\n";
        Assert.Equal(new(3, 3, 0, 0, null), await ImportAsync(book.Id, file));

        // Somebody who was only in the list by an address has a contact now, as in a list that is made by hand.
        var people = (await client.SendAsync("POST", "contacts/query", new(), Contract.ContactQuery, Contract.ContactWindow)).Items;
        Assert.Equal(["ben@example.org", "Crew", "Jörg Müller", "Ann Pier"], people.Select(contact => contact.DisplayName));
        var crew = await client.GetAsync($"contacts/{people[1].ContactId}", Contract.ContactDetail);
        Assert.Equal(["ann@example.org", "ben@example.org"], crew.Members.Select(member => member.Address!).Order());

        // The same file changes nothing, also what somebody has changed since.
        await client.SendAsync("PATCH", $"contacts/{people[3].ContactId}", new(Notes: "Changed"), Contract.ContactChangeRequest, Contract.ContactDetail);
        await client.SynchronizeAsync();
        Assert.Equal(new(3, 0, 3, 0, null), await ImportAsync(book.Id, file));

        // Out again and into another address book.
        using var plain = client.User.OpenBrowser(server, withApiHeaders: false);
        using var export = await plain.GetAsync($"api/v1/address-books/{book.Id}/export", _token);
        Assert.Equal(("attachment", "Contacts.vcf"), (export.Content.Headers.ContentDisposition!.DispositionType, export.Content.Headers.ContentDisposition.FileNameStar));
        var text = await export.Content.ReadAsStringAsync(_token);
        Assert.Equal((4, 4), (text.Split("BEGIN:VCARD\r\n").Length - 1, text.Split("END:VCARD\r\n").Length - 1));
        Assert.Contains("X-SHOE:39\r\n", text, StringComparison.Ordinal);
        var other = Guid.CreateVersion7();
        await client.SendAsync("POST", "address-books", new(other, book.AccountId, "Other"), Contract.AddressBookCreateRequest, Contract.AddressBookSummary);
        Assert.Equal(new(4, 4, 0, 0, null), await ImportAsync(other, text));
        Assert.Equal(4, (await client.SendAsync("POST", "contacts/query", new([other]), Contract.ContactQuery, Contract.ContactWindow)).Total);

        async Task<ImportResponse> ImportAsync(Guid id, string content)
        {
            using var body = new ByteArrayContent(Encoding.UTF8.GetBytes(content)) { Headers = { ContentType = new("text/vcard") } };
            using var response = await client.Browser.PostAsync($"api/v1/address-books/{id}/actions/import-contacts", body, _token);
            return await client.ReadAsync(response, Contract.ImportResponse);
        }
    }

    [Fact]
    public async Task A_calendar_is_one_file_with_its_events_and_tasks()
    {
        using var client = await GroupwareClient.OpenAsync(server);
        await client.CreateEventAsync(new(GroupwareClient.At("2027-01-04T10:00:00"), GroupwareClient.At("2027-01-04T11:00:00"), "Review; all"));
        await client.CreateEventAsync(new(GroupwareClient.At("2027-01-05T10:00:00"), GroupwareClient.At("2027-01-05T11:00:00"), "Second"));
        await client.CreateTaskAsync(new("Write it down"));
        using var plain = client.User.OpenBrowser(server, withApiHeaders: false);
        using var export = await plain.GetAsync($"api/v1/calendars/{client.Calendar.Id}/export", _token);
        var text = await export.Content.ReadAsStringAsync(_token);
        Assert.Equal($"{client.Calendar.Name}.ics", export.Content.Headers.ContentDisposition!.FileNameStar);
        Assert.Contains("SUMMARY:Review\\; all\r\n", text, StringComparison.Ordinal);
        Assert.Contains("SUMMARY:Write it down\r\n", text, StringComparison.Ordinal);
        Assert.Equal((2, 3), (text.Split("VCALENDAR\r\n").Length - 1, text.Split("BEGIN:VTIMEZONE").Length + text.Split("BEGIN:VEVENT").Length - 2));

        // Nobody else gets it.
        using var stranger = await GroupwareClient.OpenAsync(server);
        using var other = stranger.User.OpenBrowser(server, withApiHeaders: false);
        using var refused = await other.GetAsync($"api/v1/calendars/{client.Calendar.Id}/export", _token);
        Assert.Equal(System.Net.HttpStatusCode.NotFound, refused.StatusCode);
    }

    [Fact]
    public async Task A_series_with_its_exceptions_goes_out_of_one_calendar_and_into_another()
    {
        using var client = await GroupwareClient.OpenAsync(server);
        var id = (await client.CreateEventAsync(new(GroupwareClient.At("2027-03-22T09:00:00"), GroupwareClient.At("2027-03-22T10:00:00"), "Stand-up", Recurrence: new(new("weekly", DaysOfWeek: ["monday"], FirstDayOfWeek: "monday"), Count: 4)))).Summary.EventId;
        await client.CreateEventAsync(new(GroupwareClient.At("2027-03-23T09:00:00", "America/New_York"), GroupwareClient.At("2027-03-23T10:00:00", "America/New_York"), "Call"));
        var rows = (await client.QueryAsync("2027-03-01T00:00:00Z", "2027-05-01T00:00:00Z")).Items.Where(row => row.EventId == id).ToList();
        await client.ChangeEventAsync(id, new(new(GroupwareClient.At("2027-03-30T14:00:00"), GroupwareClient.At("2027-03-30T15:00:00"), "Moved"), "Europe/Berlin", "this", rows[1].OccurrenceKey));
        await client.DeleteAsync($"events/{id}?scope=this&occurrenceKey={rows[2].OccurrenceKey}");
        var before = await ReadAsync(client.Calendar.Id);
        Assert.Equal(["Stand-up 2027-03-22T09:00:00", "Call 2027-03-23T14:00:00", "Moved 2027-03-30T14:00:00", "Stand-up 2027-04-12T09:00:00"], before);

        using var plain = client.User.OpenBrowser(server, withApiHeaders: false);
        var file = await plain.GetByteArrayAsync($"api/v1/calendars/{client.Calendar.Id}/export", _token);
        var other = Guid.CreateVersion7();
        await client.SendAsync("POST", "calendars", new(other, client.Calendar.AccountId, "Copy"), Contract.CalendarCreateRequest, Contract.CalendarSummary);
        using var body = new ByteArrayContent(file) { Headers = { ContentType = new("text/calendar") } };
        using var response = await client.Browser.PostAsync($"api/v1/calendars/{other}/actions/import?zone=Europe/Berlin", body, _token);
        Assert.Equal(new(2, 2, 0, 0, null), await client.ReadAsync(response, Contract.ImportResponse));
        Assert.Equal(before, await ReadAsync(other));

        async Task<IReadOnlyList<string>> ReadAsync(Guid calendar) =>
            [.. (await client.QueryAsync("2027-03-01T00:00:00Z", "2027-05-01T00:00:00Z")).Items.Where(row => row.CalendarId == calendar).Select(row => $"{row.Title} {row.DisplayStart}")];
    }

    [Fact]
    public async Task A_table_of_another_program_brings_its_people_once()
    {
        using var client = await GroupwareClient.OpenAsync(server);
        var book = (await client.GetAsync("address-books", Contract.AddressBookListResponse)).Items.Single();
        foreach (var expected in new ImportResponse[] { new(2, 2, 0, 0, null), new(2, 0, 2, 0, null) })
        {
            using var response = await client.Browser.PostAsync($"api/v1/address-books/{book.Id}/actions/import-contacts",
                new ByteArrayContent(Encoding.UTF8.GetBytes("First Name,Last Name,E-mail Address\nAnn,Pier,ann@example.org\nBen,Kai,\n")), _token);
            Assert.Equal(expected, await response.Content.ReadFromJsonAsync(Contract.ImportResponse, _token));
        }
    }

    [Theory]
    [InlineData("Date,Amount\n2026-01-01,5\n")]
    [InlineData("")]
    public async Task Another_file_is_refused(string text)
    {
        using var client = await GroupwareClient.OpenAsync(server);
        var book = (await client.GetAsync("address-books", Contract.AddressBookListResponse)).Items.Single();
        using var response = await client.Browser.PostAsync($"api/v1/address-books/{book.Id}/actions/import-contacts", new ByteArrayContent(Encoding.UTF8.GetBytes(text)), _token);
        await response.AssertProblemAsync(422, ProblemCodes.NoContacts);
    }
}
