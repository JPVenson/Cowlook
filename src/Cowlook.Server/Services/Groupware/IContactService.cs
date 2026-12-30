using Cowlook.Contracts;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;

namespace Cowlook.Server.Services.Groupware;

/// <summary>Address books and contacts of a person.</summary>
/// <exception cref="ResourceNotFoundException">The contact or the address book does not exist or belongs to somebody else.</exception>
public interface IContactService
{
    Task<IReadOnlyList<AddressBookSummary>> ListBooksAsync(PrincipalScope scope, CancellationToken cancellationToken);

    Task<AddressBookSummary> CreateBookAsync(PrincipalScope scope, AddressBookCreateRequest request, CancellationToken cancellationToken);

    Task<AddressBookSummary> ChangeBookAsync(PrincipalScope scope, Guid id, AddressBookChangeRequest request, CancellationToken cancellationToken);

    /// <summary>Deletes an address book with everybody in it, or takes one of a colleague out of the list.</summary>
    Task DeleteBookAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken);

    Task<ContactWindow> QueryAsync(PrincipalScope scope, ContactQuery query, CancellationToken cancellationToken);

    Task<ContactDetail> GetAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken);

    Task<ContactDetail> CreateAsync(PrincipalScope scope, ContactCreateRequest request, CancellationToken cancellationToken);

    /// <param name="ifMatch">The version the change was built on, or null.</param>
    Task<ContactDetail> ChangeAsync(PrincipalScope scope, Guid id, ContactChangeRequest request, string? ifMatch, CancellationToken cancellationToken);

    /// <summary>Puts a contact into another address book, also one of another account. A list stays with its people.</summary>
    Task MoveAsync(PrincipalScope scope, Guid id, ContactMoveRequest request, CancellationToken cancellationToken);

    /// <summary>Contacts of writable address books that are probably the same person.</summary>
    Task<ContactDuplicateList> ListDuplicatesAsync(PrincipalScope scope, CancellationToken cancellationToken);

    /// <summary>
    /// The contact gets everything the others have and it does not, then the others go. Distribution lists that named one of them name somebody
    /// with the same address afterwards. It can be repeated.
    /// </summary>
    Task<ContactDetail> MergeAsync(PrincipalScope scope, Guid id, ContactMergeRequest request, CancellationToken cancellationToken);

    Task DeleteAsync(PrincipalScope scope, Guid id, string? ifMatch, CancellationToken cancellationToken);

    /// <summary>The picture of a contact. It comes from strangers, so only its bytes can say what it is.</summary>
    /// <summary>Whose picture can be shown beside their mail.</summary>
    Task<ContactPhotoList> ListPhotosAsync(PrincipalScope scope, CancellationToken cancellationToken);

    Task<byte[]> ReadPhotoAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken);
}
