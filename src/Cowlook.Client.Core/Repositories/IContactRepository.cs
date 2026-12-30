using Cowlook.Contracts;

namespace Cowlook.Client.Core.Repositories;

public interface IContactRepository
{
    Task<IReadOnlyList<AddressBookSummary>> ListBooksAsync(CancellationToken cancellationToken);

    Task<AddressBookSummary> CreateBookAsync(AddressBookCreateRequest request, CancellationToken cancellationToken);

    Task<AddressBookSummary> ChangeBookAsync(Guid id, AddressBookChangeRequest change, CancellationToken cancellationToken);

    /// <summary>One of a colleague only disappears from the list.</summary>
    Task DeleteBookAsync(Guid id, CancellationToken cancellationToken);

    /// <param name="start">Of the answer to the request before. 0 to begin.</param>
    Task<ImportResponse> ImportAsync(Guid bookId, byte[] file, int start, CancellationToken cancellationToken);

    /// <summary>Where the browser gets the address book as a file.</summary>
    string GetExportAddress(Guid bookId);

    Task<ContactWindow> QueryAsync(ContactQuery query, CancellationToken cancellationToken);

    Task<IReadOnlyList<ContactPhoto>> ListPhotosAsync(CancellationToken cancellationToken);

    Task<ContactDetail> GetAsync(Guid id, CancellationToken cancellationToken);

    Task<ContactDetail> CreateAsync(ContactCreateRequest request, CancellationToken cancellationToken);

    /// <param name="etag">What the person was looking at, or null to change whatever is there.</param>
    Task<ContactDetail> ChangeAsync(Guid id, ContactChangeRequest change, string? etag, CancellationToken cancellationToken);

    Task MoveAsync(Guid id, ContactMoveRequest request, CancellationToken cancellationToken);

    Task<IReadOnlyList<ContactDuplicates>> ListDuplicatesAsync(CancellationToken cancellationToken);

    Task<ContactDetail> MergeAsync(Guid id, ContactMergeRequest request, CancellationToken cancellationToken);

    Task DeleteAsync(Guid id, CancellationToken cancellationToken);
}
