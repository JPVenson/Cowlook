using Cowlook.Contracts;
using Cowlook.Core.Identifiers;

namespace Cowlook.Server.Services.Groupware;

/// <summary>Address books that several people use.</summary>
/// <exception cref="Core.Errors.ResourceNotFoundException">The person has no such address book or account.</exception>
/// <exception cref="Core.Providers.ProviderException">The server failed or refused.</exception>
public interface IAddressBookSharingService
{
    Task<AddressBookShareList> ListAsync(PrincipalScope scope, Guid bookId, CancellationToken cancellationToken);

    Task<AddressBookShareList> ShareAsync(PrincipalScope scope, Guid bookId, AddressBookShareRequest request, CancellationToken cancellationToken);

    Task<AddressBookShareList> UnshareAsync(PrincipalScope scope, Guid bookId, string person, CancellationToken cancellationToken);

    /// <summary>What a colleague lets this person see.</summary>
    Task<SharedAddressBookList> ListSharedAsync(PrincipalScope scope, Guid accountId, string owner, CancellationToken cancellationToken);

    /// <summary>Adds an address book of a colleague. It goes again when it is deleted, which leaves the book itself alone.</summary>
    Task<AddressBookSummary> AddSharedAsync(PrincipalScope scope, SharedAddressBookRequest request, CancellationToken cancellationToken);
}
