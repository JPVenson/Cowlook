using System.Net;
using Cowlook.Client.Core.Repositories;
using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <remarks>The list is a window on what the server has, because an address book of an organisation can have thousands of people.</remarks>
public sealed class ContactService : IContactService
{
    private const int PageSize = 100;

    private readonly IContactRepository _repository;
    private readonly ClientSession _session;
    private readonly Dictionary<int, ContactSummary> _rows = [];
    private readonly Dictionary<int, Task<bool>> _pages = [];
    private int _generation;
    private Guid? _selection;
    private bool _isOpen;

    /// <summary>Something was read since the list has changed. Without it "no rows" would look like a complete answer.</summary>
    private bool _isAnswered;
    private bool _byFirstName;

    public ContactService(IContactRepository repository, ILiveService live, ClientSession session)
    {
        (_repository, _session) = (repository, session);
        live.ChangeReceived += Follow;
        session.Ended += Clear;
    }

    public event Action? Changed;
    public event Action? ListChanged;

    public IReadOnlyList<AddressBookSummary> Books { get; private set; } = [];
    public Guid? BookId { get; private set; }
    public string Search { get; private set; } = "";
    public IReadOnlyList<string>? Addresses { get; private set; }
    public MailAddress? NewPerson { get; set; }
    public int? Total { get; private set; }
    public IReadOnlyDictionary<string, int> Letters { get; private set; } = new Dictionary<string, int>();
    public bool HasReadError { get; private set; }
    public ContactDetail? Selected { get; private set; }
    public bool IsSelectedLoaded { get; private set; }
    public bool IsSaving { get; private set; }
    public string? Problem { get; private set; }
    public bool IsBookProblem { get; private set; }

    public AddressBookSummary? TargetBook => Books.FirstOrDefault(book => book.Id == BookId && book.CanWrite)
        ?? Books.FirstOrDefault(book => book is { IsDefault: true, CanWrite: true }) ?? Books.FirstOrDefault(book => book.CanWrite);

    public async Task OpenAsync()
    {
        _isOpen = true;
        await Task.WhenAll(ReadBooksAsync(), ShowAsync(BookId, Search, Addresses));
    }

    public Task LoadBooksAsync() => ReadBooksAsync();

    public void Leave() => _isOpen = false;

    public async Task<ContactSummary?> FindAsync(string address)
    {
        try
        {
            var found = await _repository.QueryAsync(new(Text: address, Limit: 20), _session.Lifetime);
            return found.Items.FirstOrDefault(contact => string.Equals(contact.Email, address, StringComparison.OrdinalIgnoreCase)) ?? (found.Items is [{ Kind: not "list" } only] ? only : null);
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            _session.EndIfRefused(exception);
            return null;
        }
    }

    public Task<ContactWindow?> BrowseAsync(Guid? bookId, string search) =>
        TryReadAsync(() => _repository.QueryAsync(new(bookId is { } id ? [id] : null, string.IsNullOrWhiteSpace(search) ? null : search.Trim(), Limit: 200), _session.Lifetime));

    public async Task<IReadOnlyList<MailAddress>> ResolveAsync(IReadOnlyList<ContactSummary> contacts)
    {
        var people = new List<MailAddress>();
        foreach (var contact in contacts)
        {
            if (contact.Kind != "list")
            {
                people.AddRange(contact.Email is { } address ? [new MailAddress(contact.DisplayName, address)] : []);
            }
            else if (await TryReadAsync(() => _repository.GetAsync(contact.ContactId, _session.Lifetime)) is { } list)
            {
                people.AddRange(list.Members.Where(member => member.Address is not null).Select(member => new MailAddress(member.Name, member.Address!)));
            }
        }

        return [.. people.DistinctBy(person => person.Address, StringComparer.OrdinalIgnoreCase)];
    }

    private async Task<T?> TryReadAsync<T>(Func<Task<T>> request) where T : class
    {
        try
        {
            return await request();
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            _session.EndIfRefused(exception);
            return null;
        }
    }

    public Task ShowAsync(Guid? bookId, string search, IReadOnlyList<string>? addresses = null)
    {
        (BookId, Search, Addresses, Total, Letters, HasReadError) = (bookId, search.Trim(), addresses, null, new Dictionary<string, int>(), false);
        Reload();
        return ReadPageAsync(0);
    }

    public Task OrderAsync(bool byFirstName)
    {
        if (_byFirstName == byFirstName)
        {
            return Task.CompletedTask;
        }

        _byFirstName = byFirstName;
        return _isOpen ? ShowAsync(BookId, Search, Addresses) : Task.CompletedTask;
    }

    public async Task<(IReadOnlyList<ContactSummary?> Rows, int Total)> ReadAsync(int start, int count, CancellationToken cancellationToken)
    {
        while (true)
        {
            var generation = _generation;
            var end = Math.Min(start + count, Total ?? 1);
            var missing = Enumerable.Range(start, Math.Max(0, end - start)).Where(position => !_rows.ContainsKey(position)).Select(position => position / PageSize).Distinct().ToArray();
            if (Total is { } total && _isAnswered && missing.Length == 0)
            {
                return ([.. Enumerable.Range(start, Math.Max(0, end - start)).Select(position => _rows.GetValueOrDefault(position))], total);
            }

            var answers = await Task.WhenAll((missing.Length == 0 ? [0] : missing).Select(page => ReadPageAsync(page * PageSize)));
            cancellationToken.ThrowIfCancellationRequested();
            if (answers.Contains(false) && generation == _generation)
            {
                return ([], Total ?? 0);
            }
        }
    }

    public async Task SelectAsync(ContactSummary contact)
    {
        (_selection, Problem, IsBookProblem, IsSelectedLoaded) = (contact.ContactId, null, false, false);
        Selected = new(contact, null, null, contact.Email is { } email ? [new(email)] : [], contact.Phone is { } phone ? [new(phone)] : [], contact.Company, null, contact.JobTitle, null, [], [], null);
        Changed?.Invoke();
        await LoadSelectedAsync();
    }

    public Task SelectAsync(Guid contactId)
    {
        (_selection, Problem, IsBookProblem) = (contactId, null, false);
        return LoadSelectedAsync();
    }

    public void CloseSelected()
    {
        (_selection, Selected, IsSelectedLoaded) = (null, null, false);
        Changed?.Invoke();
    }

    public void ForgetProblem()
    {
        Problem = null;
        Changed?.Invoke();
    }

    public async Task<bool> CreateBookAsync(string name, Guid? accountId = null)
    {
        if (Books is not [var first, ..])
        {
            return false;
        }

        var id = Guid.CreateVersion7();
        var account = accountId ?? first.AccountId;
        var isMade = await ChangeBookAsync(async token =>
        {
            var made = await _repository.CreateBookAsync(new(id, account, name), token);
            var place = Books.Index().Where(entry => entry.Item.AccountId == account).Select(entry => entry.Index + 1).LastOrDefault(Books.Count);
            Books = [.. Books.Take(place), made, .. Books.Skip(place)];
        });
        if (isMade)
        {
            await ShowAsync(id, "");
        }

        return isMade;
    }

    public Task<bool> RenameBookAsync(Guid bookId, string name) => ChangeBookAsync(async token =>
    {
        var renamed = await _repository.ChangeBookAsync(bookId, new(name), token);
        Books = [.. Books.Select(book => book.Id == bookId ? renamed : book)];
    });

    public Task<bool> ChooseBookAsync(Guid bookId) => ChangeBookAsync(async token =>
    {
        await _repository.ChangeBookAsync(bookId, new(IsDefault: true), token);

        // The one that was chosen before can be deleted from now on, and that is for the server to say.
        Books = await _repository.ListBooksAsync(token);
    });

    public Task<bool> DeleteBookAsync(Guid bookId) => ChangeBookAsync(async token =>
    {
        await _repository.DeleteBookAsync(bookId, token);
        Books = [.. Books.Where(book => book.Id != bookId)];
        if (BookId == bookId)
        {
            _ = ShowAsync(null, Search);
        }
    });

    private async Task<bool> ChangeBookAsync(Func<CancellationToken, Task> send)
    {
        var isDone = await WriteAsync(send, () => { });
        if (!isDone)
        {
            IsBookProblem = true;
            Changed?.Invoke();
        }

        return isDone;
    }

    public Task<ImportOutcome> ImportAsync(Guid bookId, IReadOnlyList<LocalFile> files, Action<ImportProgress> progressed) =>
        FileImport.RunAsync(_session, files, (file, start) => _repository.ImportAsync(bookId, file, start, _session.Lifetime), progressed, ProblemCodes.NoContacts, "offline");

    public string GetExportAddress(Guid bookId) => _repository.GetExportAddress(bookId);

    public async Task<bool> CreateAsync(Guid bookId, ContactDraft draft)
    {
        if (Books.FirstOrDefault(book => book.Id == bookId) is not { } target)
        {
            Problem = ProblemCodes.NotFound;
            return false;
        }

        var id = Guid.CreateVersion7();
        var before = (_selection, Selected, IsSelectedLoaded);
        (_selection, Selected, IsSelectedLoaded) = (id, ContactEdit.Create(id, target, draft), true);
        return await WriteAsync(async token => Accept(await _repository.CreateAsync(new(id, bookId, draft), token)), () =>
        {
            if (_selection == id)
            {
                (_selection, Selected, IsSelectedLoaded) = before;
            }
        });
    }

    public async Task<bool> ChangeAsync(ContactDetail seen, ContactChangeRequest change, bool overwrites = false)
    {
        var id = seen.Summary.ContactId;
        var before = Selected;
        if (_selection == id)
        {
            Selected = ContactEdit.Apply(seen, change);
        }

        return await WriteAsync(async token =>
        {
            for (var version = seen; ;)
            {
                try
                {
                    Accept(await _repository.ChangeAsync(id, change, overwrites ? null : version.Summary.Etag, token));
                    return;
                }
                catch (ApiException exception) when (exception.Problem is { Code: ProblemCodes.StateMismatch, Current.Contact: { } now })
                {
                    before = now;
                    if (!ContactEdit.FitsOn(change, version, now))
                    {
                        throw;
                    }

                    version = now;
                }
            }
        }, () =>
        {
            if (_selection == id)
            {
                Selected = before;
            }
        });
    }

    public async Task<bool> MoveAsync(ContactSummary contact, AddressBookSummary target)
    {
        // It gets a new id there, and whoever looks at it goes on doing so.
        var id = Guid.CreateVersion7();
        return await WriteAsync(async token =>
        {
            await _repository.MoveAsync(contact.ContactId, new(target.Id, id), token);
            if (_selection == contact.ContactId && Selected is { } seen)
            {
                (_selection, Selected, IsSelectedLoaded) = (id, seen with { Summary = seen.Summary with { ContactId = id, AddressBookId = target.Id, AccountId = target.AccountId } }, false);
            }
        }, () => { }) && await ReadAgainAsync();

        async Task<bool> ReadAgainAsync()
        {
            Reload();
            await LoadSelectedAsync();
            return true;
        }
    }

    public async Task<IReadOnlyList<ContactDuplicates>?> FindDuplicatesAsync() => await TryReadAsync(() => _repository.ListDuplicatesAsync(_session.Lifetime));

    public async Task<bool> MergeAsync(ContactSummary contact, IReadOnlyList<ContactSummary> others)
    {
        if (await TryReadAsync(() => _repository.MergeAsync(contact.ContactId, new([.. others.Select(other => other.ContactId)]), _session.Lifetime)) is not { } merged)
        {
            return false;
        }

        if (_selection is { } open && (open == contact.ContactId || others.Any(other => other.ContactId == open)))
        {
            (_selection, Selected, IsSelectedLoaded) = (merged.Summary.ContactId, merged, true);
        }

        Reload();
        Changed?.Invoke();
        return true;
    }

    public async Task<bool> DeleteAsync(ContactSummary contact)
    {
        var before = (_selection, Selected, IsSelectedLoaded);
        if (_selection == contact.ContactId)
        {
            (_selection, Selected, IsSelectedLoaded) = (null, null, false);
        }

        Remove(contact.ContactId);
        return await WriteAsync(async token =>
        {
            try
            {
                await _repository.DeleteAsync(contact.ContactId, token);
            }
            catch (ApiException exception) when (exception.StatusCode == HttpStatusCode.NotFound)
            {
                // Somebody was faster. It is gone, as it should be.
            }
        }, () =>
        {
            if (_selection is null)
            {
                (_selection, Selected, IsSelectedLoaded) = before;
            }
        });
    }

    private void Follow(ChangeEvent change)
    {
        if (!_isOpen)
        {
            return;
        }

        if (change.Type == StateTypes.AddressBook)
        {
            _ = ReadBooksAsync();
        }
        else if (change.Type == StateTypes.Contact)
        {
            Reload();
            _ = ReadBooksAsync();
            _ = IsSaving ? Task.CompletedTask : LoadSelectedAsync();
        }
    }

    private async Task ReadBooksAsync()
    {
        try
        {
            Books = await _repository.ListBooksAsync(_session.Lifetime);
            if (BookId is { } id && Books.All(book => book.Id != id))
            {
                _ = ShowAsync(null, Search);
            }

            Changed?.Invoke();
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            // What is on the screen is still useful. The list says that something is wrong.
            _session.EndIfRefused(exception);
        }
    }

    /// <summary>Drops the pages but keeps the number of rows, so that the scroll bar does not jump.</summary>
    private void Reload()
    {
        _generation++;
        _isAnswered = false;
        _rows.Clear();
        _pages.Clear();
        ListChanged?.Invoke();
        if (Total == 0)
        {
            // An empty list has no rows on the screen that would ask for themselves.
            _ = ReadPageAsync(0);
        }
    }

    private Task<bool> ReadPageAsync(int position)
    {
        if (_pages.TryGetValue(position, out var running))
        {
            return running;
        }

        var page = QueryAsync(position);
        if (!page.IsCompleted || page.Result)
        {
            _pages[position] = page;
        }

        return page;
    }

    /// <returns>False if the page could not be read.</returns>
    private async Task<bool> QueryAsync(int position)
    {
        var generation = _generation;
        try
        {
            var window = await _repository.QueryAsync(new(BookId is { } id ? [id] : null, Search.Length == 0 ? null : Search, Position: position, Limit: PageSize, Addresses: Addresses, Order: _byFirstName ? "firstName" : "lastName"), _session.Lifetime);
            if (generation != _generation)
            {
                return true;
            }

            if (Total is { } known && known != window.Total && _rows.Count > 0)
            {
                // Somebody was added or removed between two pages. What was read before does not fit any more.
                _rows.Clear();
                _pages.Clear();
                _generation++;
                ListChanged?.Invoke();
            }

            (Total, Letters, HasReadError, _isAnswered) = (window.Total, window.Letters, false, true);
            foreach (var (index, row) in window.Items.Index())
            {
                _rows[window.Position + index] = row;
            }

            Changed?.Invoke();
            return true;
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            if (generation == _generation)
            {
                HasReadError = !_session.Lifetime.IsCancellationRequested;
                _pages.Remove(position);
                _session.EndIfRefused(exception);
                Changed?.Invoke();
            }

            return false;
        }
    }

    private async Task LoadSelectedAsync()
    {
        if (_selection is not { } id)
        {
            return;
        }

        try
        {
            var detail = await _repository.GetAsync(id, _session.Lifetime);
            if (_selection == id && !IsSaving)
            {
                (Selected, IsSelectedLoaded) = (detail, true);
            }
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            _session.EndIfRefused(exception);
            if (_selection == id && !IsSaving)
            {
                Problem = CodeOf(exception);
                if (exception is ApiException { StatusCode: HttpStatusCode.NotFound })
                {
                    (_selection, Selected, IsSelectedLoaded) = (null, null, false);
                }
            }
        }

        Changed?.Invoke();
    }

    private async Task<bool> WriteAsync(Func<CancellationToken, Task> send, Action takeBack)
    {
        (IsSaving, Problem, IsBookProblem) = (true, null, false);
        Changed?.Invoke();
        try
        {
            await send(_session.Lifetime);
            return true;
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            _session.EndIfRefused(exception);
            Problem = _session.Lifetime.IsCancellationRequested ? null : CodeOf(exception);
            takeBack();
            return false;
        }
        finally
        {
            IsSaving = false;
            Reload();
            _ = ReadBooksAsync();
            Changed?.Invoke();
        }
    }

    private void Accept(ContactDetail answer)
    {
        if (_selection == answer.Summary.ContactId)
        {
            (Selected, IsSelectedLoaded) = (answer, true);
        }
    }

    /// <summary>Takes a row out before the server has confirmed it.</summary>
    private void Remove(Guid id)
    {
        if (_rows.Where(entry => entry.Value.ContactId == id).Select(entry => (int?)entry.Key).FirstOrDefault() is not { } position)
        {
            return;
        }

        foreach (var (key, row) in _rows.Where(entry => entry.Key >= position).OrderBy(entry => entry.Key).ToArray())
        {
            _rows.Remove(key);
            if (key > position)
            {
                _rows[key - 1] = row;
            }
        }

        // Each letter reaches to the next one. The one that has nobody left goes as well.
        var letters = Letters.OrderBy(entry => entry.Value).ToList();
        var ends = letters.Skip(1).Select(entry => entry.Value).Append(Total ?? 0);
        Letters = letters.Zip(ends, (letter, end) => (letter.Key, Start: Shift(letter.Value), End: Shift(end))).Where(letter => letter.End > letter.Start).ToDictionary(letter => letter.Key, letter => letter.Start);
        Total--;
        ListChanged?.Invoke();

        int Shift(int place) => place > position ? place - 1 : place;
    }

    private static string CodeOf(Exception exception) => exception is ApiException { Problem.Code: { } code } ? code : "offline";

    private void Clear()
    {
        Reload();
        (_isOpen, Books, BookId, Search, Total, _selection, Selected, IsSelectedLoaded, Problem) = (false, [], null, "", null, null, null, false, null);
    }
}
