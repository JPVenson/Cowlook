using System.Xml.Linq;
using Cowlook.Core.Calendar;
using Cowlook.Core.Contacts;
using Cowlook.Core.Providers;
using Cowlook.Providers.Dav.Protocol;
using Cowlook.Providers.Dav.Text;

namespace Cowlook.Providers.Dav.Contacts;

/// <summary>CardDAV (RFC 6352).</summary>
internal sealed class ContactsProvider(DavSession session, DavOptions options) : CollectionProvider(session, options), IContactsProvider
{
    protected override PayloadFormat Format => PayloadFormat.VCard;

    protected override string Extension => ".vcf";

    protected override string ContentType => "text/vcard; charset=utf-8";

    protected override (XName Report, XName Data) Multiget => (DavNames.CardDav + "addressbook-multiget", DavNames.AddressData);

    public async Task<IReadOnlyList<RemoteAddressBook>> ListAddressBooksAsync(CancellationToken cancellationToken)
    {
        var homes = await Session.GetHomesAsync(cancellationToken);
        var books = new List<RemoteAddressBook>();
        foreach (var home in homes.AddressBookHomes)
        {
            var resources = await Session.ListCollectionsAsync(home, [DavNames.ResourceType, DavNames.DisplayName, DavNames.Owner,
                DavNames.Privileges, DavNames.CollectionTag, DavNames.SyncToken], cancellationToken);
            books.AddRange(resources.Where(resource => resource.HasChild(DavNames.ResourceType, DavNames.AddressBook))
                .Select(resource => ReadAddressBook(resource, homes)));
        }

        return [.. books.DistinctBy(book => book.Key)];
    }

    public async Task<RemoteAddressBook> CreateAddressBookAsync(Guid id, string name, CancellationToken cancellationToken)
    {
        var homes = await Session.GetHomesAsync(cancellationToken);
        if (homes.AddressBookHomes.Count == 0)
        {
            throw new ProviderException(ProviderErrorKind.NotSupported, "The account has no address books.");
        }

        // RFC 5689. There is no request of CardDAV for it.
        var path = homes.AddressBookHomes[0] + id.ToString("D") + "/";
        var response = await Session.SendAsync(new("MKCOL", path)
        {
            Xml = new(DavNames.Dav + "mkcol", new XElement(DavNames.Dav + "set", new XElement(DavNames.Dav + "prop",
                new XElement(DavNames.ResourceType, new XElement(DavNames.Dav + "collection"), new XElement(DavNames.AddressBook)),
                new XElement(DavNames.DisplayName, name))))
        }, cancellationToken);
        var book = (await ListAddressBooksAsync(cancellationToken)).FirstOrDefault(book => book.Key == path)
            ?? throw (response.IsSuccess ? new ProviderException(ProviderErrorKind.ProtocolViolation, "The new address book cannot be found.") : DavErrors.From(response));
        if (!response.IsSuccess || book.Name == name)
        {
            return book;
        }

        // SOGo makes the address book and ignores its name.
        var answer = await Session.QueryAsync(new("PROPPATCH", path)
        {
            Xml = new(DavNames.Dav + "propertyupdate", new XElement(DavNames.Dav + "set", new XElement(DavNames.Dav + "prop", new XElement(DavNames.DisplayName, name))))
        }, cancellationToken);
        return answer.Resources.Any(resource => resource.Properties.ContainsKey(DavNames.DisplayName))
            ? book with { Name = name }
            : throw new ProviderException(ProviderErrorKind.Rejected, "The server does not store the name.");
    }

    protected override async Task<IReadOnlyList<string>> GetHomesAsync(CancellationToken cancellationToken) =>
        (await Session.GetHomesAsync(cancellationToken)).AddressBookHomes;

    protected override void CheckContent(string raw)
    {
        CheckSize(raw);
        var card = ContentDocument.Read(raw, ParseLimits.Stored, out var status)?.Root.Components.ToList();
        if (status != ParseStatus.Ok || card is not [{ Name: "VCARD" }] || string.IsNullOrWhiteSpace(card[0].Find("UID")?.Value))
        {
            throw new ProviderException(ProviderErrorKind.Rejected, "The contact is damaged or has no UID.");
        }

        // SOGo would only change the number of the version and leave the rest as it is.
        if (Session.Profile.RefusesOtherCardVersions && card[0].Find("VERSION")?.Value.Trim() != "3.0")
        {
            throw new ProviderException(ProviderErrorKind.Rejected, "The server takes only contacts of version 3.0.");
        }
    }

    protected override string? ReadUid(string raw) =>
        ContentDocument.Read(raw, ParseLimits.Stored, out _)?.Root.Components.FirstOrDefault()?.Find("UID")?.Text.Trim();

    /// <summary>The caller creates contacts with a UID of its own, so a double one is not looked up.</summary>
    protected override Task<RemoteObject?> FindByUidAsync(string collection, string raw, CancellationToken cancellationToken) =>
        Task.FromResult<RemoteObject?>(null);

    private RemoteAddressBook ReadAddressBook(DavResource resource, DavHomes homes)
    {
        var path = DavPath.AsCollection(resource.Path);
        var owner = resource.Hrefs(DavNames.Owner).Select(href => DavPath.Normalize(href, Session.BaseUrl)).OfType<string>()
            .Select(DavPath.AsCollection).FirstOrDefault();
        var kind = resource.HasChild(DavNames.ResourceType, DavNames.Directory) ? AddressBookKind.Directory
            : owner is not null && homes.Principal is not null && owner != homes.Principal ? AddressBookKind.Shared
            : Session.Profile.HasFixedLayout && DavPath.Name(path) == "collected" ? AddressBookKind.Collected
            : AddressBookKind.Personal;
        var privileges = resource.Properties.TryGetValue(DavNames.Privileges, out var element)
            ? element.Elements(DavNames.Dav + "privilege").Elements().Select(item => item.Name.LocalName).ToHashSet()
            : null;
        var canWrite = privileges?.Overlaps(["write", "write-content", "bind"]) ?? kind == AddressBookKind.Personal;
        return new(path, resource.Text(DavNames.DisplayName) ?? DavPath.Name(path), kind, canWrite && kind != AddressBookKind.Directory,
            ReadTag(resource), Session.Profile.CardVersion, Session.Profile.HasFixedLayout && kind == AddressBookKind.Personal && DavPath.Name(path) == "personal");
    }
}
