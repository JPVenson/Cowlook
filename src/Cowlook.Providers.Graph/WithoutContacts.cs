using Cowlook.Core.Contacts;
using Cowlook.Core.Providers;

namespace Cowlook.Providers.Graph;

/// <summary>Nobody has asked the person for their contacts, so there are no address books.</summary>
internal sealed class WithoutContacts : IContactsProvider
{
    public static readonly WithoutContacts Instance = new();

    public ContactListFormat ListFormat => ContactListFormat.Card;

    public Task<IReadOnlyList<RemoteAddressBook>> ListAddressBooksAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<RemoteAddressBook>>([]);

    public Task<RemoteAddressBook> CreateAddressBookAsync(Guid id, string name, CancellationToken cancellationToken) => throw Missing();

    public Task RenameAddressBookAsync(string bookKey, string name, CancellationToken cancellationToken) => throw Missing();

    public Task DeleteAddressBookAsync(string bookKey, CancellationToken cancellationToken) => throw Missing();

    public IAsyncEnumerable<ObjectBatch> SyncAsync(ObjectSyncRequest request, CancellationToken cancellationToken) => throw Missing();

    public Task<ObjectFetchResult> FetchAsync(string collectionKey, IReadOnlyCollection<string> keys, CancellationToken cancellationToken) => throw Missing();

    public Task<WriteResult> CreateAsync(NewObject item, CancellationToken cancellationToken) => throw Missing();

    public Task<WriteResult> UpdateAsync(RemoteObject item, CancellationToken cancellationToken) => throw Missing();

    public Task<WriteResult> MoveAsync(RemoteObject item, string targetCollectionKey, CancellationToken cancellationToken) => throw Missing();

    public Task<WriteResult> DeleteAsync(string key, string version, CancellationToken cancellationToken) => throw Missing();

    private static ProviderException Missing() => new(ProviderErrorKind.NotSupported, "This account has no contacts here.");
}
