using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <summary>Address books, the list of people, and the one somebody looks at.</summary>
public interface IContactService
{
    event Action? Changed;

    /// <summary>Raised when the list has to be read again from its first visible row.</summary>
    event Action? ListChanged;

    IReadOnlyList<AddressBookSummary> Books { get; }

    /// <summary>Null for all books.</summary>
    Guid? BookId { get; }
    string Search { get; }

    /// <summary>Only people with one of these addresses are shown, or null for everybody. The favourites are such a list.</summary>
    IReadOnlyList<string>? Addresses { get; }

    /// <summary>People of the whole list, or null until the first answer.</summary>
    int? Total { get; }

    /// <summary>Where each initial begins in the list.</summary>
    IReadOnlyDictionary<string, int> Letters { get; }
    bool HasReadError { get; }

    ContactDetail? Selected { get; }

    /// <summary>False while only what the row knows is there.</summary>
    bool IsSelectedLoaded { get; }

    /// <summary>A change is on its way to the server.</summary>
    bool IsSaving { get; }

    /// <summary>Why the last change was not stored: a constant of <see cref="ProblemCodes"/>, or <c>offline</c>.</summary>
    string? Problem { get; }

    /// <summary>The problem concerns an address book and no contact.</summary>
    bool IsBookProblem { get; }

    /// <summary>The book a new contact goes to, or null if there is none.</summary>
    AddressBookSummary? TargetBook { get; }

    /// <summary>Somebody the form for a new contact begins with. The page takes it away.</summary>
    MailAddress? NewPerson { get; set; }

    /// <summary>The contact with exactly this address, or null.</summary>
    Task<ContactSummary?> FindAsync(string address);

    /// <summary>Begins to follow changes. Call it when the page appears.</summary>
    Task OpenAsync();

    void Leave();

    Task ShowAsync(Guid? bookId, string search, IReadOnlyList<string>? addresses = null);

    /// <summary>Lists the same people by another name.</summary>
    Task OrderAsync(bool byFirstName);

    /// <summary>Reads rows of the list. A row that cannot be read is null.</summary>
    Task<(IReadOnlyList<ContactSummary?> Rows, int Total)> ReadAsync(int start, int count, CancellationToken cancellationToken);

    Task SelectAsync(ContactSummary contact);

    /// <summary>Opens somebody the list does not show, such as a member of a distribution list.</summary>
    Task SelectAsync(Guid contactId);

    void CloseSelected();

    void ForgetProblem();

    /// <summary>The account whose server lets people share address books, or null.</summary>
    Guid? SharingAccount => Books.FirstOrDefault(book => book.CanShare)?.AccountId;

    Task<bool> RenameBookAsync(Guid bookId, string name);

    /// <summary>New contacts go there from now on.</summary>
    Task<bool> ChooseBookAsync(Guid bookId);

    /// <summary>Deletes an address book with everybody in it, or takes one of a colleague out of the list.</summary>
    Task<bool> DeleteBookAsync(Guid bookId);

    /// <summary>Creates an address book and opens it.</summary>
    /// <param name="accountId">Null for the own account.</param>
    /// <returns>Whether it exists now.</returns>
    Task<bool> CreateBookAsync(string name, Guid? accountId = null);

    /// <summary>For something outside the page of people that needs the address books.</summary>
    Task LoadBooksAsync();

    /// <summary>Puts the contacts of files into an address book.</summary>
    /// <param name="progressed">Told how far it is, as often as that is known.</param>
    /// <returns>What became of them. The problem is a constant of <see cref="ProblemCodes"/> or <c>offline</c>.</returns>
    Task<ImportOutcome> ImportAsync(Guid bookId, IReadOnlyList<LocalFile> files, Action<ImportProgress> progressed);

    /// <summary>Where the browser gets an address book as a file.</summary>
    string GetExportAddress(Guid bookId);

    /// <returns>Whether it is stored. If not, the form belongs back on the screen.</returns>
    Task<bool> CreateAsync(Guid bookId, ContactDraft draft);

    /// <param name="overwrites">Change it although the same was changed elsewhere.</param>
    /// <returns>Whether it is stored. After <c>state-mismatch</c> <see cref="Selected"/> is what the other one has stored.</returns>
    Task<bool> ChangeAsync(ContactDetail seen, ContactChangeRequest change, bool overwrites = false);

    /// <summary>Puts a contact into another address book, also one of another mailbox.</summary>
    Task<bool> MoveAsync(ContactSummary contact, AddressBookSummary target);

    Task<bool> DeleteAsync(ContactSummary contact);

    /// <summary>Contacts that are probably the same person.</summary>
    /// <returns>Null without an answer.</returns>
    Task<IReadOnlyList<ContactDuplicates>?> FindDuplicatesAsync();

    /// <summary>Makes one contact out of several.</summary>
    /// <param name="contact">The one that stays.</param>
    Task<bool> MergeAsync(ContactSummary contact, IReadOnlyList<ContactSummary> others);

    /// <summary>For a dialog in which somebody picks people. The page of the address books does not notice it.</summary>
    /// <param name="bookId">Null for all books.</param>
    /// <returns>The first of them, or null without an answer.</returns>
    Task<ContactWindow?> BrowseAsync(Guid? bookId, string search);

    /// <summary>The addresses of people and of everybody in distribution lists, each once.</summary>
    Task<IReadOnlyList<MailAddress>> ResolveAsync(IReadOnlyList<ContactSummary> contacts);
}
