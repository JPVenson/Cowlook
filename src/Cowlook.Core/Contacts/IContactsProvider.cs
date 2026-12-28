using Cowlook.Core.Providers;

namespace Cowlook.Core.Contacts;

/// <summary>The address books of one account.</summary>
public interface IContactsProvider : ICollectionProvider
{
    Task<IReadOnlyList<RemoteAddressBook>> ListAddressBooksAsync(CancellationToken cancellationToken);

    /// <summary>Makes an address book. A repeated request finds what the first one made.</summary>
    Task<RemoteAddressBook> CreateAddressBookAsync(Guid id, string name, CancellationToken cancellationToken);
}
