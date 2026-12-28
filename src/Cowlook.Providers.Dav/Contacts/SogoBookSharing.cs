using System.Xml.Linq;
using Cowlook.Core.Contacts;
using Cowlook.Providers.Dav.Protocol;

namespace Cowlook.Providers.Dav.Contacts;

/// <summary>Shares address books in the way of SOGo. There are four rights, each a role of its own.</summary>
/// <param name="readBook">Reads a collection, seen from the principal of this account.</param>
internal sealed class SogoBookSharing(DavSession session, IReadOnlyList<XName> properties, Func<DavResource, DavHomes, RemoteAddressBook> readBook) : IContactsSharing
{
    private const string Viewer = "ObjectViewer", Editor = "ObjectEditor", Creator = "ObjectCreator", Eraser = "ObjectEraser";

    private readonly SogoAcl _acl = new(session);

    public async Task<IReadOnlyList<BookGrant>> ListGrantsAsync(string bookKey, CancellationToken cancellationToken) =>
    [
        .. (await _acl.ListAsync(await CheckAsync(bookKey, cancellationToken), cancellationToken)).Select(entry => new BookGrant(entry.Person, entry.IsGroup, entry.Name,
            new(entry.Roles.Contains(Viewer), entry.Roles.Contains(Editor), entry.Roles.Contains(Creator), entry.Roles.Contains(Eraser))))
    ];

    public async Task SetGrantAsync(string bookKey, string? person, BookRights rights, CancellationToken cancellationToken) =>
        await _acl.SetAsync(await CheckAsync(bookKey, cancellationToken), person, new[]
        {
            (Role: Viewer, IsOn: rights.CanRead), (Role: Editor, IsOn: rights.CanEdit), (Role: Creator, IsOn: rights.CanCreate), (Role: Eraser, IsOn: rights.CanDelete)
        }.Where(entry => entry.IsOn).Select(entry => entry.Role), cancellationToken);

    public async Task RemoveGrantAsync(string bookKey, string person, CancellationToken cancellationToken) =>
        await _acl.RemoveAsync(await CheckAsync(bookKey, cancellationToken), person, cancellationToken);

    public Task<string?> FindPersonAsync(string address, CancellationToken cancellationToken) => _acl.FindPersonAsync(address, cancellationToken);

    public async Task<IReadOnlyList<RemoteAddressBook>> ListOfferedAsync(string owner, CancellationToken cancellationToken)
    {
        var homes = await session.GetHomesAsync(cancellationToken);
        var resources = (await session.FindPropertiesAsync(_acl.HomeOf(owner) + "Contacts/", 1, properties, cancellationToken)).Resources;

        // What the colleague has from others is not theirs to offer, and the directory is there for everybody.
        return [.. resources.Where(resource => resource.HasChild(DavNames.ResourceType, DavNames.AddressBook)).Select(resource => readBook(resource, homes))
            .Where(book => book.Kind == AddressBookKind.Shared && string.Equals(book.OwnerAddress, owner, StringComparison.OrdinalIgnoreCase)).DistinctBy(book => book.Key)];
    }

    public Task SubscribeAsync(string owner, string offeredKey, CancellationToken cancellationToken) =>
        _acl.SubscribeAsync(session.CheckCollection(offeredKey, [_acl.HomeOf(owner) + "Contacts/"]), cancellationToken);

    public async Task UnsubscribeAsync(string bookKey, CancellationToken cancellationToken) => await _acl.UnsubscribeAsync(await CheckAsync(bookKey, cancellationToken), cancellationToken);

    private async Task<string> CheckAsync(string bookKey, CancellationToken cancellationToken) =>
        session.CheckCollection(bookKey, (await session.GetHomesAsync(cancellationToken)).AddressBookHomes);
}
