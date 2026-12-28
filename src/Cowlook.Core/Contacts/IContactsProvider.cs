using Cowlook.Core.Providers;

namespace Cowlook.Core.Contacts;

/// <summary>The address books of one account.</summary>
public interface IContactsProvider : ICollectionProvider
{
    Task<IReadOnlyList<RemoteAddressBook>> ListAddressBooksAsync(CancellationToken cancellationToken);
}
