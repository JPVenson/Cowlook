using System.Net;
using Cowlook.Contracts;
using Cowlook.Core.Repositories;
using Cowlook.Server.Services.Groupware;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Cowlook.Integration.Tests;

public sealed class ContactTests(CowlookServer server)
{
    private const string Picture = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==";
    private static readonly string[] Names = ["Zoe Adler", "Émile Zola", "Ben Carter", "Bea Curie", "42 Taxi"];
    private static readonly CowlookJsonContext Contract = CowlookJsonContext.Default;
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_contact_is_created_changed_and_deleted_at_the_server()
    {
        using var client = await GroupwareClient.OpenAsync(server);
        var request = new ContactCreateRequest(Guid.CreateVersion7(), null, new(new("Ada", "Lovelace", Prefix: "Lady"), Emails: [new("ada@example.org", "work"), new("ada@home.example", "home", IsPreferred: true)],
            Phones: [new("+44 20 1234", "mobile", "work")], Company: "Engines Ltd", Department: "Analysis", JobTitle: "Programmer", Notes: "First of all"));
        var created = await client.SendAsync("POST", "contacts", request, Contract.ContactCreateRequest, Contract.ContactDetail);
        Assert.Equal(("Lady Ada Lovelace", "Lovelace, Ada", "ada@home.example", "+44 20 1234", "Engines Ltd"),
            (created.Summary.DisplayName, created.Summary.SortName, created.Summary.Email, created.Summary.Phone, created.Summary.Company));
        Assert.Equal(("Analysis", "First of all", "mobile"), (created.Department, created.Notes, created.Phones.Single().Kind));

        var changed = await client.SendAsync("PATCH", $"contacts/{request.Id}", new(new("Ada", "Byron"), Company: "", Phones: []), Contract.ContactChangeRequest, Contract.ContactDetail, created.Summary.Etag);
        Assert.Equal(("Ada Byron", null, "Analysis", null, 2), (changed.Summary.DisplayName, changed.Company, changed.Department, changed.Summary.Phone, changed.Emails.Count));
        using (var stale = await client.SendAsync("PATCH", $"contacts/{request.Id}", new(Notes: "x"), Contract.ContactChangeRequest, created.Summary.Etag))
        {
            Assert.Equal("Ada Byron", (await stale.AssertProblemAsync(412, ProblemCodes.StateMismatch)).Current!.Contact!.Summary.DisplayName);
        }

        // A name that somebody chose stays when the company changes.
        changed = await client.SendAsync("PATCH", $"contacts/{request.Id}", new(DisplayName: "Countess", Company: "Engines"), Contract.ContactChangeRequest, Contract.ContactDetail);
        changed = await client.SendAsync("PATCH", $"contacts/{request.Id}", new(Company: "Machines"), Contract.ContactChangeRequest, Contract.ContactDetail);
        Assert.Equal(("Countess", "Machines"), (changed.Summary.DisplayName, changed.Company));

        // A company has no first name, and its entry follows the person who is added later.
        var company = await client.SendAsync("POST", "contacts", new(Guid.CreateVersion7(), null, new(Company: "Harbour Ltd")), Contract.ContactCreateRequest, Contract.ContactDetail);
        Assert.Equal(("Harbour Ltd", "Harbour Ltd", null), (company.Summary.DisplayName, company.Summary.SortName, company.Name));
        company = await client.SendAsync("PATCH", $"contacts/{company.Summary.ContactId}", new(new("Ann", "Pier")), Contract.ContactChangeRequest, Contract.ContactDetail);
        Assert.Equal(("Ann Pier", "Harbour Ltd"), (company.Summary.DisplayName, company.Company));

        await client.DeleteAsync($"contacts/{request.Id}");
        using var gone = await client.Browser.GetAsync($"api/v1/contacts/{request.Id}", _token);
        await gone.AssertProblemAsync(404, ProblemCodes.NotFound);
    }

    [Fact]
    public async Task Several_contacts_of_one_person_become_one()
    {
        using var client = await GroupwareClient.OpenAsync(server);
        var ann = await AddAsync(new(new("Ann", "Pier"), Emails: [new("ann@example.org", "work", IsPreferred: true)], Phones: [new("+49 40 123")], Company: "Harbour Ltd", Notes: "Met in Kiel"));
        var other = await AddAsync(new(new("Ann", "Pier"), Emails: [new("ANN@example.org"), new("ann@home.example", "home", IsPreferred: true)], Phones: [new("(+49) 40-123"), new("0171 5", "mobile")], Company: "Another Ltd",
            JobTitle: "Pilot", Birthday: new(5, 17, 1990), Notes: "Likes herring", Photo: Convert.FromBase64String(Picture)));
        var mail = await AddAsync(new(Emails: [new("ann@home.example")]));
        var ben = await AddAsync(new(new("Ben", "Carter"), Emails: [new("ben@example.org")]));
        await AddAsync(new(new("Ben"), Emails: [new("another.ben@example.org")]));
        var list = await AddAsync(new(DisplayName: "Crew", Members: [new("Ann", "ann@home.example"), new("Ben", "ben@example.org")]));

        // The same address or the whole name. "Ben" alone says nothing.
        var found = Assert.Single((await client.GetAsync("contact-duplicates", Contract.ContactDuplicateList)).Items).Contacts;
        Assert.Equal(other, found[0].ContactId);
        Assert.Equal(new[] { ann, other, mail }.Order(), found.Select(contact => contact.ContactId).Order());

        var merged = await client.SendAsync("POST", $"contacts/{ann}/actions/merge", new([other, mail]), Contract.ContactMergeRequest, Contract.ContactDetail);
        Assert.Equal(["ann@example.org", "ann@home.example"], merged.Emails.Select(email => email.Address));
        Assert.Equal("ann@example.org", merged.Summary.Email);
        Assert.Equal(["+49 40 123", "0171 5"], merged.Phones.Select(phone => phone.Number));
        Assert.Equal(("Harbour Ltd", "Pilot", "Met in Kiel\n\nLikes herring", new ContactBirthday(5, 17, 1990), true), (merged.Company, merged.JobTitle, merged.Notes, merged.Birthday, merged.Summary.HasPhoto));
        Assert.Empty((await client.GetAsync("contact-duplicates", Contract.ContactDuplicateList)).Items);
        foreach (var gone in new[] { other, mail })
        {
            using var answer = await client.Browser.GetAsync($"api/v1/contacts/{gone}", _token);
            await answer.AssertProblemAsync(404, ProblemCodes.NotFound);
        }

        // Whoever was in a distribution list still is.
        var members = (await client.GetAsync($"contacts/{list}", Contract.ContactDetail)).Members;
        Assert.Equal(new Guid?[] { ann, ben }.Order(), members.Select(member => member.ContactId).Order());

        // Once more after a lost answer, and never with a list.
        merged = await client.SendAsync("POST", $"contacts/{ann}/actions/merge", new([other, mail]), Contract.ContactMergeRequest, Contract.ContactDetail);
        Assert.Equal(2, merged.Emails.Count);
        using var refused = await client.SendAsync("POST", $"contacts/{ann}/actions/merge", new([list]), Contract.ContactMergeRequest);
        await refused.AssertProblemAsync(400, ProblemCodes.ValidationFailed);

        // The favourites are people with certain addresses, and nobody whose address only ends in the same way.
        var some = await client.SendAsync("POST", "contacts/query", new(Addresses: ["Ben@example.org", "nobody@example.org"]), Contract.ContactQuery, Contract.ContactWindow);
        Assert.Equal((ben, 1), (Assert.Single(some.Items).ContactId, some.Total));

        async Task<Guid> AddAsync(ContactDraft draft) =>
            (await client.SendAsync("POST", "contacts", new(Guid.CreateVersion7(), null, draft), Contract.ContactCreateRequest, Contract.ContactDetail)).Summary.ContactId;
    }

    [Fact]
    public async Task Postal_addresses_and_birthdays_are_kept_and_cleared()
    {
        using var client = await GroupwareClient.OpenAsync(server);
        var address = new ContactAddress("Quay 1\nBuilding B", "20457", "Hamburg", null, "Germany", Extension: "2nd floor", Use: "work");
        var draft = new ContactDraft(new("Ann", "Pier"), Addresses: [address], Birthday: new(2, 29));
        var created = await client.SendAsync("POST", "contacts", new(Guid.CreateVersion7(), null, draft), Contract.ContactCreateRequest, Contract.ContactDetail);
        Assert.Equal([address], created.Addresses!);
        Assert.Equal(new ContactBirthday(2, 29), created.Birthday);
        var id = created.Summary.ContactId;
        Assert.Equal(id, Assert.Single((await client.SendAsync("POST", "contacts/query", new(Text: "hamburg quay"), Contract.ContactQuery, Contract.ContactWindow)).Items).ContactId);

        // Something else changes, and both stay.
        var changed = await ChangeAsync(new(Notes: "Harbour master"));
        Assert.Equal([address], changed.Addresses!);
        Assert.Equal(new ContactBirthday(2, 29), changed.Birthday);
        changed = await ChangeAsync(new(Birthday: new(5, 17, 1990), Addresses: [address with { City = "Kiel" }, new(City: "Rome", Label: "Summer")]));
        Assert.Equal((new ContactBirthday(5, 17, 1990), "Kiel", "Summer"), (changed.Birthday, changed.Addresses![0].City, changed.Addresses[1].Label));
        changed = await ChangeAsync(new(Addresses: [], RemoveBirthday: true));
        Assert.Empty(changed.Addresses!);
        Assert.Null(changed.Birthday);

        foreach (var (wrong, pointer) in new (ContactDraft, string)[] { (draft with { Birthday = new(2, 29, 2027) }, "/contact/birthday/day"), (draft with { Addresses = [new(Use: "home")] }, "/contact/addresses/0") })
        {
            using var refused = await client.SendAsync("POST", "contacts", new(Guid.CreateVersion7(), null, wrong), Contract.ContactCreateRequest);
            Assert.Equal([pointer], (await refused.AssertProblemAsync(400, ProblemCodes.ValidationFailed)).Pointers());
        }

        Task<ContactDetail> ChangeAsync(ContactChangeRequest change) => client.SendAsync("PATCH", $"contacts/{id}", change, Contract.ContactChangeRequest, Contract.ContactDetail);
    }

    [Fact]
    public async Task An_address_book_is_created_under_the_id_of_the_client()
    {
        using var client = await GroupwareClient.OpenAsync(server);
        var request = new AddressBookCreateRequest(Guid.CreateVersion7(), client.Calendar.AccountId, "Agents");
        var book = await CreateAsync();
        Assert.Equal((request.Id, "Agents", "personal", true, false), (book.Id, book.Name, book.Kind, book.CanWrite, book.IsDefault));
        Assert.Equal(request.Id, (await CreateAsync()).Id);
        var contact = await client.SendAsync("POST", "contacts", new(Guid.CreateVersion7(), request.Id, new(Company: "Ropes Ltd")), Contract.ContactCreateRequest, Contract.ContactDetail);
        Assert.Equal(request.Id, contact.Summary.AddressBookId);
        await client.SynchronizeAsync();
        var books = (await client.GetAsync("address-books", Contract.AddressBookListResponse)).Items;
        Assert.Equal([("Agents", 1, true, false), ("Contacts", 0, true, true)], books.Select(item => (item.Name, item.ContactCount, item.IsLoaded, item.IsDefault)));

        // It comes first by its name, and new contacts still go where they went before.
        contact = await client.SendAsync("POST", "contacts", new(Guid.CreateVersion7(), null, new(Company: "Sails Ltd")), Contract.ContactCreateRequest, Contract.ContactDetail);
        Assert.Equal(books.Single(item => item.IsDefault).Id, contact.Summary.AddressBookId);

        Task<AddressBookSummary> CreateAsync() => client.SendAsync("POST", "address-books", request, Contract.AddressBookCreateRequest, Contract.AddressBookSummary);
    }

    [Fact]
    public async Task A_web_address_is_a_page_unless_another_program_has_stored_something_else()
    {
        using var client = await GroupwareClient.OpenAsync(server);
        var id = Guid.CreateVersion7();
        var created = await client.SendAsync("POST", "contacts", new(id, null, new(Company: "Ropes Ltd", WebAddresses: [new(" www.example.org/ropes ", "work")])), Contract.ContactCreateRequest, Contract.ContactDetail);
        Assert.Equal([new("https://www.example.org/ropes", "work")], created.WebAddresses!);
        var changed = await client.SendAsync("PATCH", $"contacts/{id}", new(Notes: "x"), Contract.ContactChangeRequest, Contract.ContactDetail);
        Assert.Equal(created.WebAddresses!, changed.WebAddresses!);

        using (var refused = await client.SendAsync("PATCH", $"contacts/{id}", new(WebAddresses: [created.WebAddresses![0], new("javascript:alert(1)")]), Contract.ContactChangeRequest))
        {
            Assert.Equal(["/webAddresses/1/address"], (await refused.AssertProblemAsync(400, ProblemCodes.ValidationFailed)).Pointers());
        }

        Assert.Empty((await client.SendAsync("PATCH", $"contacts/{id}", new(WebAddresses: []), Contract.ContactChangeRequest, Contract.ContactDetail)).WebAddresses!);
    }

    [Fact]
    public async Task New_contacts_go_to_the_address_book_that_was_chosen()
    {
        using var client = await GroupwareClient.OpenAsync(server);
        var id = Guid.CreateVersion7();
        await client.SendAsync("POST", "address-books", new(id, client.Calendar.AccountId, "Agents"), Contract.AddressBookCreateRequest, Contract.AddressBookSummary);
        var chosen = await client.SendAsync("PATCH", $"address-books/{id}", new(IsDefault: true), Contract.AddressBookChangeRequest, Contract.AddressBookSummary);
        Assert.Equal(("Agents", true, false), (chosen.Name, chosen.IsDefault, chosen.CanDelete));

        // The choice stays when the server is asked again and when the address book gets another name.
        await client.SynchronizeAsync();
        await client.SendAsync("PATCH", $"address-books/{id}", new("Agents of the harbour"), Contract.AddressBookChangeRequest, Contract.AddressBookSummary);
        Assert.Equal([("Agents of the harbour", true, false), ("Contacts", false, true)], await ListAsync());
        var contact = await client.SendAsync("POST", "contacts", new(Guid.CreateVersion7(), null, new(Company: "Ropes Ltd")), Contract.ContactCreateRequest, Contract.ContactDetail);
        Assert.Equal(id, contact.Summary.AddressBookId);

        // Somebody deletes it with another program. The next one takes its place.
        await DavServer.Current.DeleteAsync(client.User.Address, $"{client.User.Address}/{id:D}/");
        await client.SynchronizeAsync();
        Assert.Equal([("Contacts", true, false)], await ListAsync());

        async Task<IEnumerable<(string, bool, bool)>> ListAsync() =>
            (await client.GetAsync("address-books", Contract.AddressBookListResponse)).Items.Select(book => (book.Name, book.IsDefault, book.CanDelete));
    }

    [Fact]
    public async Task An_address_book_gets_another_name_and_is_deleted_with_everybody_in_it()
    {
        using var client = await GroupwareClient.OpenAsync(server);
        var id = Guid.CreateVersion7();
        var book = await client.SendAsync("POST", "address-books", new(id, client.Calendar.AccountId, "Agents"), Contract.AddressBookCreateRequest, Contract.AddressBookSummary);
        Assert.Equal((true, true, false, false), (book.CanRename, book.CanDelete, book.CanShare, book.CanLeave)); // Radicale lets nobody share.
        var contact = await client.SendAsync("POST", "contacts", new(Guid.CreateVersion7(), id, new(Company: "Ropes Ltd")), Contract.ContactCreateRequest, Contract.ContactDetail);

        Assert.Equal("Old agents", (await client.SendAsync("PATCH", $"address-books/{id}", new(" Old agents "), Contract.AddressBookChangeRequest, Contract.AddressBookSummary)).Name);
        await client.SynchronizeAsync();
        var books = (await client.GetAsync("address-books", Contract.AddressBookListResponse)).Items;
        Assert.Equal([("Contacts", 0), ("Old agents", 1)], books.Select(item => (item.Name, item.ContactCount)));

        // New contacts need a place.
        var usual = books.Single(item => item.IsDefault);
        Assert.False(usual.CanDelete);
        using (var refused = await client.Browser.DeleteAsync($"api/v1/address-books/{usual.Id}", _token))
        {
            await refused.AssertProblemAsync(403, ProblemCodes.PermissionDenied);
        }

        Assert.Equal(HttpStatusCode.NoContent, (await client.Browser.DeleteAsync($"api/v1/address-books/{id}", _token)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.Browser.DeleteAsync($"api/v1/address-books/{id}", _token)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.Browser.GetAsync($"api/v1/contacts/{contact.Summary.ContactId}", _token)).StatusCode);
        await client.SynchronizeAsync();
        Assert.Equal(["Contacts"], (await client.GetAsync("address-books", Contract.AddressBookListResponse)).Items.Select(item => item.Name));
    }

    [Fact]
    public async Task A_recipient_is_found_among_contacts_then_people_written_to_then_senders()
    {
        using var client = await GroupwareClient.OpenAsync(server);
        await client.User.DeliverAsync(server, "INBOX", MailServer.Letter("Hi", from: "Anna Writer <anna@writer.example>"), MailServer.Letter("Again", from: "Anton Old <ANTON@example.org>"));
        await server.Services.InScopeAsync(client.User.Scope, async services =>
        {
            await using var transaction = await services.GetRequiredService<IUnitOfWork>().BeginAsync(_token);
            await services.GetRequiredService<IPeopleRepository>().NoteUsedAsync(client.User.Scope, [new("Andy Used", "andy@example.org")], DateTimeOffset.UtcNow, _token);
            await transaction.CommitAsync(_token);
        });
        await client.SendAsync("POST", "contacts", new(Guid.CreateVersion7(), null, new(new("Anton", "Contact"), Emails: [new("anton@example.org")])), Contract.ContactCreateRequest, Contract.ContactDetail);
        await client.SendAsync("POST", "contacts", new(Guid.CreateVersion7(), null, new(new("Zed", "Other"), Emails: [new("zed@another.example")])), Contract.ContactCreateRequest, Contract.ContactDetail);

        // The name comes from the contact, and somebody whose domain begins like that is not meant.
        var found = await client.GetAsync("people?q=an", Contract.PeopleList);
        Assert.Equal([new("Anton Contact", "anton@example.org"), new("Andy Used", "andy@example.org"), new MailAddress("Anna Writer", "anna@writer.example")], found.Items);
        Assert.Empty(found.Groups);
    }

    [Fact]
    public async Task A_distribution_list_is_found_with_everybody_who_has_an_address()
    {
        using var client = await GroupwareClient.OpenAsync(server);
        var anton = await client.SendAsync("POST", "contacts", new(Guid.CreateVersion7(), null, new(new("Anton", "Contact"), Emails: [new("anton@example.org")])), Contract.ContactCreateRequest, Contract.ContactDetail);
        await DavServer.Current.PutAsync(client.User.Address, $"{await client.FindAddressBookPathAsync()}crew.vcf",
            $"BEGIN:VCARD\r\nVERSION:4.0\r\nKIND:group\r\nUID:crew\r\nFN:Harbour crew\r\nMEMBER:urn:uuid:{anton.Summary.ContactId}\r\nMEMBER:mailto:berta@example.org\r\nEND:VCARD\r\n", "text/vcard; charset=utf-8");
        await client.SynchronizeAsync();
        var group = Assert.Single((await client.GetAsync("people?q=harb", Contract.PeopleList)).Groups);
        Assert.Equal(("Harbour crew", "anton@example.org berta@example.org"), (group.Name, string.Join(' ', group.Members.Select(member => member.Address).Order(StringComparer.Ordinal))));
    }

    [Fact]
    public async Task A_distribution_list_is_made_changed_and_leaves_its_people_alone()
    {
        using var client = await GroupwareClient.OpenAsync(server);
        var ann = await client.SendAsync("POST", "contacts", new(Guid.CreateVersion7(), null, new(new("Ann", "Pier"), Emails: [new("ann@example.org")])), Contract.ContactCreateRequest, Contract.ContactDetail);

        // Somebody who is known already is not added again, whatever the case of the address. Whoever is missing gets a contact.
        var request = new ContactCreateRequest(Guid.CreateVersion7(), null, new(DisplayName: "Harbour crew", Notes: "Everybody", Members: [new("Ann", "ANN@example.org"), new("Carter, Ben", "ben@example.org")]));
        var list = await client.SendAsync("POST", "contacts", request, Contract.ContactCreateRequest, Contract.ContactDetail);
        Assert.Equal(("list", "Harbour crew", 2, true, "Everybody"), (list.Summary.Kind, list.Summary.DisplayName, list.Summary.MemberCount, list.Summary.CanEdit, list.Notes));
        Assert.Equal(["Ann Pier ann@example.org", "Carter, Ben ben@example.org"], list.Members.Select(member => $"{member.Name} {member.Address}"));
        Assert.Equal(ann.Summary.ContactId, list.Members[0].ContactId);
        Assert.Equal(3, (await QueryAsync()).Total);
        Assert.Equal("Carter, Ben", (await client.GetAsync($"contacts/{list.Members[1].ContactId}", Contract.ContactDetail)).Summary.SortName);

        // Once more after a lost answer nothing is made twice.
        Assert.Equal(list.Summary.ContactId, (await client.SendAsync("POST", "contacts", request, Contract.ContactCreateRequest, Contract.ContactDetail)).Summary.ContactId);
        Assert.Equal(3, (await QueryAsync()).Total);

        var changed = await ChangeAsync(new(DisplayName: "Crew", Members: [new(null, "ben@example.org"), new("Cleo", "cleo@example.org")]), list.Summary.Etag);
        Assert.Equal(("Crew", "Everybody"), (changed.Summary.DisplayName, changed.Notes));
        Assert.Equal(["ben@example.org", "cleo@example.org"], changed.Members.Select(member => member.Address!));
        await client.SynchronizeAsync();
        Assert.Equal(["ben@example.org", "cleo@example.org"], (await client.GetAsync($"contacts/{list.Summary.ContactId}", Contract.ContactDetail)).Members.Select(member => member.Address!));
        Assert.Equal(["ben@example.org", "cleo@example.org"], Assert.Single((await client.GetAsync("people?q=crew", Contract.PeopleList)).Groups).Members.Select(member => member.Address));
        Assert.Empty((await ChangeAsync(new(Members: []))).Members);

        // A list has nothing else, and a person has no members.
        foreach (var (id, wrong) in new (Guid, ContactChangeRequest)[] { (list.Summary.ContactId, new(Company: "Pier Ltd")), (ann.Summary.ContactId, new(Members: [])), (list.Summary.ContactId, new(Members: [new(null, "nobody")])) })
        {
            using var refused = await client.SendAsync("PATCH", $"contacts/{id}", wrong, Contract.ContactChangeRequest);
            await refused.AssertProblemAsync(400, ProblemCodes.ValidationFailed);
        }

        using (var nameless = await client.SendAsync("POST", "contacts", new(Guid.CreateVersion7(), null, new(Members: [])), Contract.ContactCreateRequest))
        {
            await nameless.AssertProblemAsync(400, ProblemCodes.ValidationFailed);
        }

        // Without the list everybody is still there.
        await client.DeleteAsync($"contacts/{list.Summary.ContactId}");
        Assert.Equal(3, (await QueryAsync()).Total);

        Task<ContactWindow> QueryAsync() => client.SendAsync("POST", "contacts/query", new(), Contract.ContactQuery, Contract.ContactWindow);

        Task<ContactDetail> ChangeAsync(ContactChangeRequest change, string? etag = null) =>
            client.SendAsync("PATCH", $"contacts/{list.Summary.ContactId}", change, Contract.ContactChangeRequest, Contract.ContactDetail, etag);
    }

    [Fact]
    public async Task The_list_is_searched_and_read_in_pages_with_letters_to_jump_to()
    {
        using var client = await GroupwareClient.OpenAsync(server);
        var user = client.User.Address;
        await CalendarSamples.CreateBookAsync(user, "people");
        foreach (var (index, name) in Names.Index())
        {
            await DavServer.Current.PutAsync(user, $"{user}/people/{index}.vcf", CalendarSamples.Contact($"uid-{index}", name, $"EMAIL:{name.Split(' ')[0].ToLowerInvariant().Replace('é', 'e')}@example.org", "TEL:+49 30 123456"), "text/vcard; charset=utf-8");
        }

        await client.SynchronizeAsync();
        var all = await QueryAsync(new());
        Assert.Equal(["Zoe Adler", "Ben Carter", "Bea Curie", "42 Taxi", "Émile Zola"], all.Items.Select(contact => contact.DisplayName));
        Assert.Equal(new Dictionary<string, int> { ["A"] = 0, ["C"] = 1, ["T"] = 3, ["Z"] = 4 }, all.Letters);
        Assert.Equal(5, all.Total);
        var byFirstName = await QueryAsync(new(Order: "firstName"));
        Assert.Equal(["Bea Curie", "Ben Carter", "Émile Zola", "Zoe Adler", "42 Taxi"], byFirstName.Items.Select(contact => contact.DisplayName));
        Assert.Equal(new Dictionary<string, int> { ["B"] = 0, ["E"] = 2, ["Z"] = 3, ["#"] = 4 }, byFirstName.Letters);
        Assert.Equal(["Émile Zola", "Zoe Adler"], (await QueryAsync(new(Position: 2, Limit: 2, Order: "firstName"))).Items.Select(contact => contact.DisplayName));
        var page = await QueryAsync(new(Position: 1, Limit: 2));
        Assert.Equal(["Ben Carter", "Bea Curie"], page.Items.Select(contact => contact.DisplayName));
        Assert.Equal(["Émile Zola"], (await QueryAsync(new(Text: "emile"))).Items.Select(contact => contact.DisplayName));
        Assert.Equal(["Ben Carter"], (await QueryAsync(new(Text: "BEN@example cart"))).Items.Select(contact => contact.DisplayName));
        Assert.Equal(5, (await QueryAsync(new(Text: "4930123"))).Total);
        Assert.Empty((await QueryAsync(new(Kind: "list"))).Items);

        // The mail side asks this service while somebody types a recipient.
        var suggested = await server.Services.InScopeAsync(client.User.Scope, services => services.GetRequiredService<IContactSuggestions>().SuggestAsync(client.User.Scope, "be", 10, _token));
        Assert.Equal([("Bea Curie", "bea@example.org", 3), ("Ben Carter", "ben@example.org", 3)], suggested.Select(item => (item.Name, item.Address!, item.Rank)));
        suggested = await server.Services.InScopeAsync(client.User.Scope, services => services.GetRequiredService<IContactSuggestions>().SuggestAsync(client.User.Scope, "cart", 10, _token));
        Assert.Equal([("Ben Carter", 2)], suggested.Select(item => (item.Name, item.Rank)));

        Task<ContactWindow> QueryAsync(ContactQuery query) => client.SendAsync("POST", "contacts/query", query, Contract.ContactQuery, Contract.ContactWindow);
    }

    [Fact]
    public async Task A_picture_is_shown_and_removed_and_other_things_are_not_taken_for_one()
    {
        using var client = await GroupwareClient.OpenAsync(server);
        var user = client.User.Address;
        await CalendarSamples.CreateBookAsync(user, "people");
        await DavServer.Current.PutAsync(user, $"{user}/people/a.vcf", CalendarSamples.Contact("a", "With Picture", $"PHOTO;ENCODING=b;TYPE=PNG:{Picture}"), "text/vcard; charset=utf-8");
        await DavServer.Current.PutAsync(user, $"{user}/people/b.vcf", CalendarSamples.Contact("b", "With Script", $"PHOTO;ENCODING=b;TYPE=PNG:{Convert.ToBase64String("<script>alert(1)</script>"u8)}"), "text/vcard; charset=utf-8");
        await client.SynchronizeAsync();
        var items = (await client.SendAsync("POST", "contacts/query", new(), Contract.ContactQuery, Contract.ContactWindow)).Items;
        using var plain = client.User.OpenBrowser(server, withApiHeaders: false);
        using (var picture = await plain.GetAsync($"api/v1/contacts/{IdOf("With Picture")}/photo", _token))
        {
            Assert.Equal((HttpStatusCode.OK, "image/png"), (picture.StatusCode, picture.Content.Headers.ContentType?.MediaType));
        }

        using (var script = await plain.GetAsync($"api/v1/contacts/{IdOf("With Script")}/photo", _token))
        {
            Assert.Equal(HttpStatusCode.NotFound, script.StatusCode);
        }

        var changed = await client.SendAsync("PATCH", $"contacts/{IdOf("With Picture")}", new(RemovePhoto: true), Contract.ContactChangeRequest, Contract.ContactDetail);
        Assert.False(changed.Summary.HasPhoto);
        Assert.Contains("X-PHONE:keep", await DavServer.Current.GetAsync(user, $"{user}/people/a.vcf"));

        // Somebody chooses one, for a contact that exists and for a new one. It can be read by everybody else.
        changed = await client.SendAsync("PATCH", $"contacts/{IdOf("With Picture")}", new(Photo: Convert.FromBase64String(Picture)), Contract.ContactChangeRequest, Contract.ContactDetail);
        Assert.True(changed.Summary.HasPhoto);
        Assert.Contains("PHOTO;ENCODING=b;TYPE=PNG:", await DavServer.Current.GetAsync(user, $"{user}/people/a.vcf"));
        var made = await client.SendAsync("POST", "contacts", new(Guid.CreateVersion7(), null, new(new("Ada"), Photo: Convert.FromBase64String(Picture))), Contract.ContactCreateRequest, Contract.ContactDetail);
        Assert.Equal(Convert.FromBase64String(Picture), await plain.GetByteArrayAsync($"api/v1/contacts/{made.Summary.ContactId}/photo", _token));

        // Wherever somebody appears by their address, the picture can stand beside it.
        made = await client.SendAsync("PATCH", $"contacts/{made.Summary.ContactId}", new(Emails: [new("ada@example.org"), new("ada@home.example")]), Contract.ContactChangeRequest, Contract.ContactDetail);
        var photos = (await client.GetAsync("contact-photos", Contract.ContactPhotoList)).Items.Where(photo => photo.ContactId == made.Summary.ContactId);
        Assert.Equal([new("ada@example.org", made.Summary.ContactId, made.Summary.Etag), new("ada@home.example", made.Summary.ContactId, made.Summary.Etag)], photos);
        using var refused = await client.SendAsync("PATCH", $"contacts/{made.Summary.ContactId}", new(Photo: "<svg/>"u8.ToArray()), Contract.ContactChangeRequest);
        await refused.AssertProblemAsync(400, ProblemCodes.ValidationFailed);

        Guid IdOf(string name) => items.Single(contact => contact.DisplayName == name).ContactId;
    }
}
