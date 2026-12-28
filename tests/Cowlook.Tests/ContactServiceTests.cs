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
        var gate = _store.Gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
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
        _store.Gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _ = _contacts.DeleteAsync(rows[1]!);
        Assert.Equal(new Dictionary<string, int> { ["A"] = 0, ["B"] = 1, ["C"] = 2 }, _contacts.Letters);
        _ = _contacts.DeleteAsync(rows[0]!);
        Assert.Equal(new Dictionary<string, int> { ["B"] = 0, ["C"] = 1 }, _contacts.Letters);
        _ = _contacts.DeleteAsync(rows[3]!);
        Assert.Equal(new Dictionary<string, int> { ["B"] = 0 }, _contacts.Letters);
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
