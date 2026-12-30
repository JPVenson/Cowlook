using System.Net;
using Cowlook.Client.Core.Repositories;
using Cowlook.Client.Core.Services;
using Cowlook.Contracts;
using Xunit;

namespace Cowlook.Tests;

/// <summary>The people part of the client without a server.</summary>
public sealed class ContactServiceTests : IDisposable
{
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;
    private readonly FakeTab _tab = new();
    private readonly Store _store = new();
    private readonly ClientSession _session;
    private readonly ContactService _contacts;

    public ContactServiceTests()
    {
        _session = new(_tab);
        _contacts = new(_store, _tab, _session);
    }

    public void Dispose() => _session.Dispose();

    [Fact]
    public async Task A_long_book_is_read_in_pages()
    {
        _store.Fill(250);
        await _contacts.OpenAsync();
        Assert.Equal((250, 1), (_contacts.Total, _store.Queries));
        var (rows, total) = await _contacts.ReadAsync(195, 20, _token);
        Assert.Equal((250, 20, 3), (total, rows.Count, _store.Queries));
        Assert.Equal("Person 195", rows[0]!.DisplayName);
        await _contacts.ReadAsync(100, 50, _token);
        Assert.Equal(3, _store.Queries);

        // Somebody has added a person elsewhere.
        _store.Fill(251);
        _tab.Raise(StateTypes.Contact);
        (rows, total) = await _contacts.ReadAsync(240, 20, _token);
        Assert.Equal((251, 11), (total, rows.Count));
    }

    [Fact]
    public async Task Whoever_looks_at_a_contact_goes_on_doing_so_when_it_moves()
    {
        _store.Fill(1);
        await _contacts.OpenAsync();
        var person = (await _contacts.ReadAsync(0, 1, _token)).Rows[0]!;
        var target = _contacts.Books[0] with { Id = Guid.NewGuid(), AccountId = Guid.NewGuid() };
        await _contacts.SelectAsync(person);
        _store.Refusal = new(HttpStatusCode.ServiceUnavailable, new("", "", 503, ProblemCodes.ProviderUnreachable, "trace"));
        Assert.False(await _contacts.MoveAsync(person, target));
        Assert.Equal((person.ContactId, ProblemCodes.ProviderUnreachable), (_contacts.Selected?.Summary.ContactId, _contacts.Problem));

        _store.Refusal = null;
        Assert.True(await _contacts.MoveAsync(person, target));
        Assert.Equal((target.Id, true, null), (_contacts.Selected?.Summary.AddressBookId, _contacts.IsSelectedLoaded, _contacts.Problem));
        Assert.NotEqual(person.ContactId, _contacts.Selected?.Summary.ContactId);
        Assert.Equal(_contacts.Selected?.Summary.ContactId, (await _contacts.ReadAsync(0, 1, _token)).Rows[0]!.ContactId);
    }

    [Fact]
    public async Task The_first_contact_of_an_empty_book_appears_by_itself()
    {
        await _contacts.OpenAsync();
        Assert.Equal(0, _contacts.Total);
        Assert.Empty((await _contacts.ReadAsync(0, 10, _token)).Rows);

        // The page of an empty list has no rows that would ask for themselves, so nobody calls ReadAsync here.
        _store.Fill(1);
        _tab.Raise(StateTypes.Contact);
        Assert.Equal(1, _contacts.Total);
        Assert.Equal("Person 0", Assert.Single((await _contacts.ReadAsync(0, 10, _token)).Rows)!.DisplayName);
        _store.Fill(0);
        _tab.Raise(StateTypes.Contact);
        Assert.Equal(0, (await _contacts.ReadAsync(0, 10, _token)).Total);
    }

    [Fact]
    public async Task A_deleted_contact_leaves_at_once_and_comes_back_if_that_fails()
    {
        _store.Fill(3);
        await _contacts.OpenAsync();
        var (rows, _) = await _contacts.ReadAsync(0, 10, _token);
        await _contacts.SelectAsync(rows[1]!);
        var gate = _store.Gate = new();
        _store.Refusal = new(HttpStatusCode.ServiceUnavailable, new("", "", 503, "provider-unreachable", "trace"));
        var deleting = _contacts.DeleteAsync(rows[1]!);
        Assert.Equal(["Person 0", "Person 2"], (await _contacts.ReadAsync(0, 10, _token)).Rows.Select(row => row!.DisplayName));
        Assert.Null(_contacts.Selected);
        gate.SetResult();
        Assert.False(await deleting);
        Assert.Equal(("provider-unreachable", "Person 1"), (_contacts.Problem, _contacts.Selected?.Summary.DisplayName));
        Assert.Equal(3, (await _contacts.ReadAsync(0, 10, _token)).Rows.Count);
    }

    [Fact]
    public async Task A_letter_leaves_with_its_last_person()
    {
        _store.Fill(4);
        _store.Letters = new() { ["A"] = 0, ["B"] = 1, ["C"] = 3 };
        await _contacts.OpenAsync();
        var (rows, _) = await _contacts.ReadAsync(0, 10, _token);
        _store.Gate = new();
        _ = _contacts.DeleteAsync(rows[1]!);
        Assert.Equal(new Dictionary<string, int> { ["A"] = 0, ["B"] = 1, ["C"] = 2 }, _contacts.Letters);
        _ = _contacts.DeleteAsync(rows[0]!);
        Assert.Equal(new Dictionary<string, int> { ["B"] = 0, ["C"] = 1 }, _contacts.Letters);
        _ = _contacts.DeleteAsync(rows[3]!);
        Assert.Equal(new Dictionary<string, int> { ["B"] = 0 }, _contacts.Letters);
    }

    [Fact]
    public async Task Picking_people_gives_each_address_once_and_the_members_of_lists()
    {
        _store.Fill(3);
        _store.Change(person => person with
        {
            Summary = person.Summary with { Kind = "list", DisplayName = "Crew" }, Members = [new("Ann", "ann@example.org", null), new("Ben", "ben@example.org", null), new("Nobody", null, null)]
        });
        var found = (await _contacts.BrowseAsync(null, " crew "))!;
        Assert.Equal(3, found.Total);
        var ann = found.Items[1] with { DisplayName = "Ann Pier", Email = "ANN@example.org" };
        Assert.Equal([new("Ann Pier", "ANN@example.org"), new("Ben", "ben@example.org")], await _contacts.ResolveAsync([ann, found.Items[0], found.Items[2]]));

        // The page of the address books has not moved.
        Assert.Equal(("", null), (_contacts.Search, _contacts.Total));
    }

    [Fact]
    public async Task A_conflict_shows_the_other_version_and_can_be_overwritten()
    {
        _store.Fill(1);
        await _contacts.OpenAsync();
        await _contacts.SelectAsync((await _contacts.ReadAsync(0, 1, _token)).Rows[0]!);
        var seen = _contacts.Selected!;
        _store.Change(detail => detail with { Company = "Harbour Ltd" });

        // Another field is no conflict.
        Assert.True(await _contacts.ChangeAsync(seen, new(JobTitle: "Captain")));
        Assert.Equal(("Harbour Ltd", "Captain"), (_contacts.Selected!.Company, _contacts.Selected.JobTitle));

        Assert.False(await _contacts.ChangeAsync(seen, new(Company: "Mine")));
        Assert.Equal((ProblemCodes.StateMismatch, "Harbour Ltd"), (_contacts.Problem, _contacts.Selected!.Company));
        Assert.True(await _contacts.ChangeAsync(seen, new(Company: "Mine"), overwrites: true));
        Assert.Equal("Mine", _contacts.Selected!.Company);
    }

    [Fact]
    public void A_form_sends_only_what_was_changed()
    {
        var contact = Store.Person(0, "1") with
        {
            Name = new("Ada", "Lovelace"), Emails = [new("ada@example.org", "work", true, "Office")], Phones = [new("+44 1", "mobile", "home")], Notes = "Met in London"
        };
        var form = ContactForm.From(contact);
        Assert.Null(form.ToChange(contact));
        form.Emails.Add(new() { Text = " ada@example.net ", Use = "home" });
        form.Phones.Add(new());
        form.Notes = "";
        var change = form.ToChange(contact)!;
        Assert.Equal([new("ada@example.org", "work", true, "Office"), new("ada@example.net", "home")], change.Emails!);
        Assert.Equal(("", (ContactName?)null, (IReadOnlyList<ContactPhone>?)null, (string?)null), (change.Notes, change.Name, change.Phones, change.DisplayName));
        Assert.False(new ContactForm { Notes = "only this" }.HasName);
        Assert.True(new ContactForm { Company = "Harbour Ltd" }.HasName);
    }

    [Fact]
    public async Task An_address_book_that_was_not_made_is_named_as_the_problem()
    {
        await _contacts.OpenAsync();
        _store.Refusal = new(HttpStatusCode.ServiceUnavailable, new("", "", 503, "provider-unreachable", "trace"));
        Assert.False(await _contacts.CreateBookAsync("Harbour"));
        Assert.Equal((true, "provider-unreachable", null), (_contacts.IsBookProblem, _contacts.Problem, _contacts.BookId));
        Assert.Single(_contacts.Books);
        _store.Fill(1);
        await _contacts.SelectAsync(Store.Person(0, "1").Summary with { ContactId = (await _store.QueryAsync(new(), _token)).Items[0].ContactId });
        Assert.Equal((false, null), (_contacts.IsBookProblem, _contacts.Problem));
    }

    [Fact]
    public void An_address_keeps_the_parts_the_form_does_not_show()
    {
        var contact = Store.Person(0, "1") with { Addresses = [new("Quay 1\nBack door", "20457", "Hamburg", null, "Germany", "PO 12", "Flat 3", "work", true, "Office")], Birthday = new(2, 29) };
        var form = ContactForm.From(contact);
        Assert.Null(form.ToChange(contact));
        form.Addresses[0].City = " Bremen ";
        form.Addresses.Add(new());
        Assert.Equal([contact.Addresses[0] with { City = "Bremen" }], form.ToChange(contact)!.Addresses!);
        form.Addresses.RemoveAt(0);
        Assert.Empty(form.ToChange(contact)!.Addresses!);
    }

    [Fact]
    public void A_web_address_gets_its_scheme_and_one_of_another_program_stays()
    {
        var contact = Store.Person(0, "1") with { WebAddresses = [new("ftp://example.org/ada", "work")] };
        var form = ContactForm.From(contact);
        Assert.Null(form.ToChange(contact));
        form.WebAddresses.Add(new() { Text = " www.example.org ", Use = "home" });
        form.WebAddresses.Add(new());
        Assert.Equal([contact.WebAddresses[0], new("https://www.example.org", "home")], form.ToChange(contact)!.WebAddresses!);
        form.WebAddresses[0].Text = "ftp://example.org/other";
        Assert.Null(ContactForm.ToWebAddress(form.WebAddresses[0]));
    }

    [Theory]
    [InlineData("example.org", "https://example.org")]
    [InlineData("http://example.org:8080/a?b=c#d", "http://example.org:8080/a?b=c#d")]
    [InlineData("javascript:alert(1)", null)]
    [InlineData("javascript://example.org/%0Aalert(1)", null)]
    [InlineData("data:text/html,x", null)]
    [InlineData("https://user:word@example.org", null)]
    [InlineData("ada@example.org", null)]
    [InlineData("two words.org", null)]
    [InlineData("https://", null)]
    [InlineData("", null)]
    public void Only_a_web_page_becomes_a_link(string text, string? expected) => Assert.Equal(expected, ContactWebAddress.Normalize(text));

    [Theory]
    [InlineData(29, 2, null, true)]
    [InlineData(29, 2, 2023, false)]
    [InlineData(31, 4, null, false)]
    [InlineData(24, null, 1990, false)]
    [InlineData(null, 5, null, false)]
    [InlineData(null, null, null, true)]
    public void A_birthday_is_a_day_that_exists(int? day, int? month, int? year, bool isValid) =>
        Assert.Equal(isValid, new ContactForm { BirthDay = day, BirthMonth = month, BirthYear = year }.IsBirthdayValid);

    [Fact]
    public void A_birthday_can_be_taken_away()
    {
        var contact = Store.Person(0, "1") with { Birthday = new(12, 24, 1990) };
        var form = ContactForm.From(contact);
        form.BirthYear = null;
        var change = form.ToChange(contact)!;
        Assert.Equal((new ContactBirthday(12, 24), false), (change.Birthday, change.RemoveBirthday));
        Assert.Equal(new ContactBirthday(12, 24), ContactEdit.Apply(contact, change).Birthday);
        (form.BirthDay, form.BirthMonth) = (null, null);
        change = form.ToChange(contact)!;
        Assert.Equal((null, true), (change.Birthday, change.RemoveBirthday));
        Assert.Null(ContactEdit.Apply(contact, change).Birthday);
        Assert.False(ContactEdit.FitsOn(change, contact, contact with { Birthday = new(12, 25, 1990) }));
    }

    private sealed class Store : IContactRepository
    {
        private static readonly AddressBookSummary Book = new(Guid.NewGuid(), Guid.Empty, "Personal", "personal", true, true, 0, true);
        private List<ContactDetail> _people = [];
        private int _version = 1;

        public int Queries { get; private set; }
        public TaskCompletionSource? Gate { get; set; }
        public ApiException? Refusal { get; set; }
        public Dictionary<string, int> Letters { get; set; } = new() { ["P"] = 0 };

        public static ContactDetail Person(int index, string etag) => new(new(Guid.NewGuid(), Book.Id, Guid.Empty, "person", $"Person {index}", $"Person {index}", null, null, null, null, null, false, true, etag),
            null, null, [], [], null, null, null, null, [], [], null);

        public void Fill(int count) => _people = [.. Enumerable.Range(0, count).Select(index => Person(index, $"{_version}"))];

        public void Change(Func<ContactDetail, ContactDetail> change)
        {
            var changed = change(_people[0]);
            _people[0] = changed with { Summary = changed.Summary with { Etag = $"{++_version}" } };
        }

        public Task<IReadOnlyList<AddressBookSummary>> ListBooksAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<AddressBookSummary>>([Book]);

        public Task<AddressBookSummary> CreateBookAsync(AddressBookCreateRequest request, CancellationToken cancellationToken) =>
            Task.FromException<AddressBookSummary>(Refusal ?? throw new NotSupportedException());

        public Task<AddressBookSummary> ChangeBookAsync(Guid id, AddressBookChangeRequest change, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task DeleteBookAsync(Guid id, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<ImportResponse> ImportAsync(Guid bookId, byte[] file, int start, CancellationToken cancellationToken) => throw new NotSupportedException();

        public string GetExportAddress(Guid bookId) => throw new NotSupportedException();

        public Task<IReadOnlyList<ContactDuplicates>> ListDuplicatesAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<ContactDetail> MergeAsync(Guid id, ContactMergeRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<ContactPhoto>> ListPhotosAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<ContactPhoto>>([]);

        public Task<ContactWindow> QueryAsync(ContactQuery query, CancellationToken cancellationToken)
        {
            Queries++;
            return Task.FromResult(new ContactWindow([.. _people.Skip(query.Position).Take(query.Limit).Select(person => person.Summary)], _people.Count, query.Position, Letters));
        }

        public Task<ContactDetail> GetAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult(_people.Single(person => person.Summary.ContactId == id));

        public Task<ContactDetail> CreateAsync(ContactCreateRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();

        public async Task<ContactDetail> ChangeAsync(Guid id, ContactChangeRequest change, string? etag, CancellationToken cancellationToken)
        {
            await WriteAsync();
            if (etag is not null && etag != _people[0].Summary.Etag)
            {
                throw new ApiException(HttpStatusCode.PreconditionFailed, new("", "", 412, ProblemCodes.StateMismatch, "trace", Current: new(Contact: _people[0])));
            }

            Change(person => ContactEdit.Apply(person, change));
            return _people[0];
        }

        public async Task MoveAsync(Guid id, ContactMoveRequest request, CancellationToken cancellationToken)
        {
            await WriteAsync();
            Change(person => person with { Summary = person.Summary with { ContactId = request.NewId, AddressBookId = request.AddressBookId } });
        }

        public async Task DeleteAsync(Guid id, CancellationToken cancellationToken)
        {
            await WriteAsync();
            _people.RemoveAll(person => person.Summary.ContactId == id);
        }

        private async Task WriteAsync()
        {
            await (Gate?.Task ?? Task.CompletedTask);
            if (Refusal is not null)
            {
                throw Refusal;
            }
        }
    }
}
