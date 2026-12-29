using System.Net.Http;
using System.Text.Json.Nodes;
using Cowlook.Core.Calendar;
using Cowlook.Core.Contacts;
using Cowlook.Core.Providers;

namespace Cowlook.Providers.Graph;

/// <summary>The contact folders of an account at Microsoft Graph as address books (architecture/13, 0). Distribution lists cannot be reached there.</summary>
internal sealed class GraphContactsProvider(GraphClient client, IContactCardParser parser) : IContactsProvider
{
    /// <summary>The main folder is in no list and has a path of its own.</summary>
    private const string Main = "main";
    private const string Folders = "me/contactFolders";
    private const string Fields = "id,changeKey,displayName,givenName,surname,middleName,title,generation,nickName,emailAddresses,homePhones,businessPhones,mobilePhone,homeAddress,businessAddress,otherAddress,"
        + "birthday,companyName,department,jobTitle,businessHomePage,personalNotes,categories,lastModifiedDateTime";

    private readonly GraphCollection _books = new(client, "/people/", item => (string?)item["changeKey"]);

    public ContactListFormat ListFormat => ContactListFormat.Card;

    public async Task<IReadOnlyList<RemoteAddressBook>> ListAddressBooksAsync(CancellationToken cancellationToken)
    {
        // Its name is that of the language of the mailbox, and the service does not tell it.
        var books = new List<RemoteAddressBook> { new(_books.KeyOf(Main), "Contacts", AddressBookKind.Personal, IsWritable: true, ChangeMarker: null, ContactCardVersion.V4) };
        await foreach (var folder in client.ListAsync($"{Folders}?$select=id,displayName&$top=100", cancellationToken))
        {
            books.Add(ReadFolder(folder));
        }

        return books;
    }

    public async Task<RemoteAddressBook> CreateAddressBookAsync(Guid id, string name, CancellationToken cancellationToken) =>
        (await ListAddressBooksAsync(cancellationToken)).FirstOrDefault(book => book.Name == name && book.Capabilities != AddressBookCapabilities.None)
        ?? ReadFolder(await _books.WriteAsync(HttpMethod.Post, Folders, new() { ["displayName"] = name }, cancellationToken));

    public Task RenameAddressBookAsync(string bookKey, string name, CancellationToken cancellationToken) =>
        _books.WriteAsync(HttpMethod.Patch, FolderOf(bookKey), new() { ["displayName"] = name }, cancellationToken);

    public Task DeleteAddressBookAsync(string bookKey, CancellationToken cancellationToken) => _books.DeleteAsync(FolderOf(bookKey), cancellationToken);

    public IAsyncEnumerable<ObjectBatch> SyncAsync(ObjectSyncRequest request, CancellationToken cancellationToken) => _books.SyncAsync(request, ContactsOf(request.CollectionKey),
        $"$select={Fields}&$top=100", "$select=id,changeKey&$top=500", async (item, isWhole) => isWhole ? item : await FindAsync(request.CollectionKey, GraphCollection.IdOf(item), cancellationToken), Read, cancellationToken);

    public Task<ObjectFetchResult> FetchAsync(string collectionKey, IReadOnlyCollection<string> keys, CancellationToken cancellationToken) =>
        _books.FetchAsync(keys, id => FindAsync(collectionKey, id, cancellationToken), Read);

    public async Task<WriteResult> CreateAsync(NewObject item, CancellationToken cancellationToken)
    {
        var body = CardWriter.Write(Parse(item.Raw));
        foreach (var name in body.Where(member => member.Value is null).Select(member => member.Key).ToArray())
        {
            body.Remove(name);
        }

        var (made, _) = await _books.CreateOnceAsync(ContactsOf(item.CollectionKey), item.Name, body, cancellationToken);
        await StorePictureAsync(item.CollectionKey, GraphCollection.IdOf(made), item.Raw, cancellationToken);
        return new(WriteOutcome.Applied, Read(item.CollectionKey, made));
    }

    public async Task<WriteResult> UpdateAsync(RemoteObject item, CancellationToken cancellationToken)
    {
        var (book, id) = _books.Split(item.Key);
        if (await FindAsync(book, id, cancellationToken) is not { } current)
        {
            return new(WriteOutcome.Gone, null);
        }

        var stored = Read(book, current);
        if (stored.Version != item.Version)
        {
            return new(WriteOutcome.Conflict, stored);
        }

        await StorePictureAsync(book, id, item.Raw, cancellationToken);
        var patch = CardWriter.Compare(Parse(stored.Raw), Parse(item.Raw));
        return new(WriteOutcome.Applied, patch.Count == 0 ? stored : Read(book, await _books.WriteAsync(HttpMethod.Patch, $"{ContactsOf(book)}/{Uri.EscapeDataString(id)}", patch, cancellationToken)));
    }

    public Task<WriteResult> MoveAsync(RemoteObject item, string targetCollectionKey, CancellationToken cancellationToken) =>
        throw new ProviderException(ProviderErrorKind.NotSupported, "The service moves no contacts from one folder to another.");

    public async Task<WriteResult> DeleteAsync(string key, string version, CancellationToken cancellationToken)
    {
        var (book, id) = _books.Split(key);
        if (await FindAsync(book, id, cancellationToken) is not { } current)
        {
            return new(WriteOutcome.Gone, null);
        }

        if ((string?)current["changeKey"] != version)
        {
            return new(WriteOutcome.Conflict, Read(book, current));
        }

        await _books.DeleteAsync($"{ContactsOf(book)}/{Uri.EscapeDataString(id)}", cancellationToken);
        return new(WriteOutcome.Applied, null);
    }

    /// <summary>
    /// cowlook does not read the pictures there, because each one is a request of its own. Whoever brings one along keeps it all the same, and
    /// Outlook shows it.
    /// </summary>
    private async Task StorePictureAsync(string book, string id, string raw, CancellationToken cancellationToken)
    {
        if (parser.ReadPhoto(raw, ParseLimits.Stored) is { Length: > 0 } picture)
        {
            await client.PutAsync($"{ContactsOf(book)}/{Uri.EscapeDataString(id)}/photo/$value", picture, picture[0] == 0x89 ? "image/png" : "image/jpeg", cancellationToken);
        }
    }

    private Contact Parse(string raw) => parser.Parse(raw, ParseLimits.Stored).Contact switch
    {
        null => throw new ProviderException(ProviderErrorKind.Rejected, "This is no contact."),
        { Kind: ContactKind.List } => throw new ProviderException(ProviderErrorKind.NotSupported, "The service has no distribution lists for other programs."),
        var contact => contact
    };

    private Task<JsonObject?> FindAsync(string book, string id, CancellationToken cancellationToken) => _books.FindAsync($"{ContactsOf(book)}/{Uri.EscapeDataString(id)}?$select={Fields}", cancellationToken);

    private RemoteAddressBook ReadFolder(JsonObject folder) => new(_books.KeyOf(GraphCollection.IdOf(folder)), (string?)folder["displayName"] ?? "", AddressBookKind.Personal, IsWritable: true,
        ChangeMarker: null, ContactCardVersion.V4, Capabilities: AddressBookCapabilities.Rename | AddressBookCapabilities.Delete);

    private static RemoteObject Read(string book, JsonObject item) => new(book + GraphCollection.IdOf(item), (string?)item["changeKey"], PayloadFormat.VCard, CardReader.Read(item));

    private string FolderOf(string bookKey) => _books.AddressOf(bookKey) is var id && id != Main ? $"{Folders}/{id}"
        : throw new ProviderException(ProviderErrorKind.NotSupported, "The main folder stays as it is.");

    private string ContactsOf(string bookKey) => bookKey == _books.KeyOf(Main) ? "me/contacts" : $"{FolderOf(bookKey)}/contacts";
}
