using Cowlook.Contracts;
using Cowlook.Core.Contacts;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;

namespace Cowlook.Server.Services.Groupware;

internal sealed class AddressBookSharingService(
    IContactRepository contacts, IContactService books, IAccountRepository accounts, IGroupwareEngine engine, IAuditRepository audit, IUnitOfWork unitOfWork,
    IServiceScopeFactory scopes, ObjectIndexer objects, ContactIndexer indexer, TimeProvider clock) : IAddressBookSharingService
{
    public async Task<AddressBookShareList> ListAsync(PrincipalScope scope, Guid bookId, CancellationToken cancellationToken)
    {
        var book = await FindOwnAsync(scope, bookId, cancellationToken);
        return await RunAsync(new(scope.PrincipalId, book.AccountId), sharing => ReadAsync(sharing, book), cancellationToken);
    }

    public async Task<AddressBookShareList> ShareAsync(PrincipalScope scope, Guid bookId, AddressBookShareRequest request, CancellationToken cancellationToken)
    {
        var book = await FindOwnAsync(scope, bookId, cancellationToken);
        var account = new AccountScope(scope.PrincipalId, book.AccountId);
        var own = (await FindAccountAsync(scope, book.AccountId.Value, cancellationToken)).Address;
        var rights = new BookRights(request.CanRead, request.CanEdit, request.CanCreate, request.CanDelete);
        var person = request.Person == ShareLevels.Everybody ? null : SharingInput.ToAddress(request.Person, "/person");
        var list = await RunAsync(account, async sharing =>
        {
            if (person is not null && (await sharing.ListGrantsAsync(book.Listed.RemoteKey, CancellationToken.None)).All(grant => grant.Person != person))
            {
                await SharingInput.RequirePersonAsync(sharing.FindPersonAsync, person, own, "/person");
            }

            await sharing.SetGrantAsync(book.Listed.RemoteKey, person, rights, CancellationToken.None);
            return await ReadAsync(sharing, book);
        }, cancellationToken);
        string[] names = [.. new[] { ("read", rights.CanRead), ("edit", rights.CanEdit), ("create", rights.CanCreate), ("delete", rights.CanDelete) }.Where(right => right.Item2).Select(right => right.Item1)];
        await NoteAsync(account, AuditEvents.AddressBookShared, $"{person ?? ShareLevels.Everybody}: {(names.Length == 0 ? "nothing" : string.Join(", ", names))}; {book.Listed.RemoteKey}");
        return list;
    }

    public async Task<AddressBookShareList> UnshareAsync(PrincipalScope scope, Guid bookId, string person, CancellationToken cancellationToken)
    {
        var book = await FindOwnAsync(scope, bookId, cancellationToken);
        var account = new AccountScope(scope.PrincipalId, book.AccountId);
        var isChanged = false;
        var list = await RunAsync(account, async sharing =>
        {
            if ((await sharing.ListGrantsAsync(book.Listed.RemoteKey, CancellationToken.None)).FirstOrDefault(grant => grant.Person is not null && grant.Person == person) is { } grant)
            {
                await sharing.RemoveGrantAsync(book.Listed.RemoteKey, grant.IsGroup ? $"@{grant.Person}" : grant.Person!, CancellationToken.None);
                isChanged = true;
            }

            return await ReadAsync(sharing, book);
        }, cancellationToken);
        if (isChanged)
        {
            await NoteAsync(account, AuditEvents.AddressBookUnshared, $"{person}; {book.Listed.RemoteKey}");
        }

        return list;
    }

    public async Task<SharedAddressBookList> ListSharedAsync(PrincipalScope scope, Guid accountId, string owner, CancellationToken cancellationToken)
    {
        var account = await FindAccountAsync(scope, accountId, cancellationToken);
        var address = SharingInput.ToAddress(owner, "owner");
        var known = await contacts.ListBooksAsync(scope, cancellationToken);
        return await RunAsync(account.Scope, async sharing =>
        {
            var name = await SharingInput.RequirePersonAsync(sharing.FindPersonAsync, address, account.Address, "owner");
            return new SharedAddressBookList(address, name == address ? null : name, [.. (await sharing.ListOfferedAsync(address, CancellationToken.None))
                .Select(book => (Book: book, Key: SharingInput.KeyOf(book.Key))).Select(item => new SharedAddressBook(item.Key, item.Book.Name, item.Book.IsWritable, FindAdded(known, account.Id, address, item.Key) is not null))]);
        }, cancellationToken);
    }

    public async Task<AddressBookSummary> AddSharedAsync(PrincipalScope scope, SharedAddressBookRequest request, CancellationToken cancellationToken)
    {
        var account = await FindAccountAsync(scope, request.AccountId, cancellationToken);
        var owner = SharingInput.ToAddress(request.Owner, "/owner");
        if (FindAdded(await contacts.ListBooksAsync(scope, cancellationToken), account.Id, owner, request.Key) is null)
        {
            await engine.RunAsync(account.Scope, async (providers, _) =>
            {
                var sharing = providers.Contacts.Sharing ?? throw Unsupported();
                await SharingInput.RequirePersonAsync(sharing.FindPersonAsync, owner, account.Address, "/owner");
                var offered = (await sharing.ListOfferedAsync(owner, CancellationToken.None)).FirstOrDefault(book => SharingInput.KeyOf(book.Key) == request.Key)
                    ?? throw GroupwareRefusedException.Invalid("/key", "This address book is not shared with the person.");
                await sharing.SubscribeAsync(owner, offered.Key, CancellationToken.None);
                await new GroupwareReader(account.Scope, scopes, objects, indexer, clock).ListBooksAsync(providers.Contacts, CancellationToken.None);
                return true;
            }, cancellationToken);

            // Its contacts come over the stream. Nobody has to wait for them.
            _ = engine.SynchronizeAsync(account.Scope, CancellationToken.None).ContinueWith(static pass => _ = pass.Exception, TaskScheduler.Default);
        }

        var added = FindAdded(await contacts.ListBooksAsync(scope, cancellationToken), account.Id, owner, request.Key) ?? throw new ResourceNotFoundException("address book");
        return (await books.ListBooksAsync(scope, cancellationToken)).Single(book => book.Id == added.Id.Value);
    }

    private static async Task<AddressBookShareList> ReadAsync(IContactsSharing sharing, AddressBookDto book) =>
        new([.. (await sharing.ListGrantsAsync(book.Listed.RemoteKey, CancellationToken.None)).Select(grant => new AddressBookShare(grant.Person ?? ShareLevels.Everybody,
            grant.Person is null ? "everybody" : grant.IsGroup ? "group" : "person", grant.Name, grant.Rights.CanRead, grant.Rights.CanEdit, grant.Rights.CanCreate, grant.Rights.CanDelete))]);

    /// <summary>SOGo names an address book of a colleague after both: the owner, an underscore, the name at the owner.</summary>
    private static AddressBookDto? FindAdded(IReadOnlyList<AddressBookDto> known, AccountId account, string owner, string key) => known.FirstOrDefault(book =>
        book.AccountId == account && book.Listed.Kind == AddressBookKind.Shared && string.Equals(book.Listed.OwnerAddress, owner, StringComparison.OrdinalIgnoreCase)
        && SharingInput.KeyOf(book.Listed.RemoteKey).EndsWith($"_{key}", StringComparison.Ordinal));

    private static GroupwareRefusedException Unsupported() => new(ProblemCodes.UnsupportedByAccount, "The server lets nobody share address books.");

    private Task<T> RunAsync<T>(AccountScope account, Func<IContactsSharing, Task<T>> work, CancellationToken cancellationToken) =>
        engine.RunAsync(account, (providers, _) => work(providers.Contacts.Sharing ?? throw Unsupported()), cancellationToken);

    private async Task NoteAsync(AccountScope account, string name, string detail)
    {
        await using var transaction = await unitOfWork.BeginAsync(CancellationToken.None);
        audit.Add(new(clock.GetUtcNow(), name, null, account.PrincipalId, account.AccountId, Detail: detail));
        await transaction.CommitAsync(CancellationToken.None);
    }

    private async Task<AddressBookDto> FindOwnAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken)
    {
        var book = (await contacts.ListBooksAsync(scope, cancellationToken)).FirstOrDefault(book => book.Id.Value == id) ?? throw new ResourceNotFoundException("address book");
        return book.Listed.Capabilities.HasFlag(AddressBookCapabilities.Share) ? book
            : throw new GroupwareRefusedException(ProblemCodes.UnsupportedByAccount, "This address book cannot be shared from here.");
    }

    private async Task<AccountDto> FindAccountAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken) =>
        (await accounts.ListAsync(scope, cancellationToken)).FirstOrDefault(account => account.Id.Value == id) ?? throw new ResourceNotFoundException("account");
}
