using Cowlook.Core.Providers;

namespace Cowlook.Core.Contacts;

/// <summary>The address books of one account.</summary>
public interface IContactsProvider : ICollectionProvider
{
    /// <summary>Null if the server lets nobody share.</summary>
    IContactsSharing? Sharing => null;

    ContactListFormat ListFormat { get; }

    Task<IReadOnlyList<RemoteAddressBook>> ListAddressBooksAsync(CancellationToken cancellationToken);

    /// <summary>Makes an address book. A repeated request finds what the first one made.</summary>
    Task<RemoteAddressBook> CreateAddressBookAsync(Guid id, string name, CancellationToken cancellationToken);

    Task RenameAddressBookAsync(string bookKey, string name, CancellationToken cancellationToken);

    /// <summary>Deletes an address book with everybody in it. It can be repeated.</summary>
    Task DeleteAddressBookAsync(string bookKey, CancellationToken cancellationToken);
}
