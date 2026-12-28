using Cowlook.Contracts;

namespace Cowlook.Client.Core.Repositories;

public interface IContactRepository
{
    Task<IReadOnlyList<AddressBookSummary>> ListBooksAsync(CancellationToken cancellationToken);

    Task<AddressBookSummary> CreateBookAsync(AddressBookCreateRequest request, CancellationToken cancellationToken);

    Task<AddressBookSummary> RenameBookAsync(Guid id, string name, CancellationToken cancellationToken);

    /// <summary>One of a colleague only disappears from the list.</summary>
    Task DeleteBookAsync(Guid id, CancellationToken cancellationToken);

    Task<ContactWindow> QueryAsync(ContactQuery query, CancellationToken cancellationToken);

    Task<IReadOnlyList<ContactPhoto>> ListPhotosAsync(CancellationToken cancellationToken);

    Task<ContactDetail> GetAsync(Guid id, CancellationToken cancellationToken);

    Task<ContactDetail> CreateAsync(ContactCreateRequest request, CancellationToken cancellationToken);

    /// <param name="etag">What the person was looking at, or null to change whatever is there.</param>
    Task<ContactDetail> ChangeAsync(Guid id, ContactChangeRequest change, string? etag, CancellationToken cancellationToken);

    Task DeleteAsync(Guid id, CancellationToken cancellationToken);
}
