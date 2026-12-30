using System.Text.RegularExpressions;
using Cowlook.Core.Contacts;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Mail;
using Cowlook.Core.Providers;
using Cowlook.Core.Repositories;
using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cowlook.Persistence.Repositories;

internal sealed class ContactRepository(CowlookDbContext database) : IContactRepository
{
    /// <summary>Sorts behind the letter z.</summary>
    private const char NoLetter = '~';

    public async Task<IReadOnlyList<AddressBookDto>> ListBooksAsync(PrincipalScope scope, CancellationToken cancellationToken)
    {
        var rows = await database.AddressBooks.Where(row => row.Account!.PrincipalId == scope.PrincipalId.Value)
            .OrderByDescending(row => row.Account!.IsPrimary).ThenBy(row => row.Account!.SortOrder).ThenBy(row => row.Account!.CreatedAt).ThenBy(row => row.AccountId)
            .Select(row => new
            {
                Book = row, row.Container!.RemoteKey, IsDefault = row.Container.Role == ContainerEntity.Default,
                Count = database.Contacts.Count(contact => contact.AccountId == row.AccountId && contact.AddressBookId == row.Id && contact.Kind != null)
            }).AsNoTracking().ToArrayAsync(cancellationToken);
        var accounts = rows.Select(row => row.Book.AccountId).Distinct().ToList();
        return [.. rows.Select(row => new AddressBookDto(new(row.Book.Id), new(row.Book.AccountId),
                new(row.RemoteKey, row.Book.Name, row.Book.Kind, row.Book.IsWritable, row.Book.CardVersion, row.IsDefault,
                    row.Book.OwnerAddress, row.Book.Capabilities), row.Count,
                StoredCheckpoint.Read(row.Book.Checkpoint), row.Book.ComparedAt))
            .OrderBy(book => accounts.IndexOf(book.AccountId.Value)).ThenBy(book => book.Listed.Kind).ThenBy(book => book.Listed.Name, StringComparer.OrdinalIgnoreCase).ThenBy(book => book.Id.Value)];
    }

    public async Task ReplaceBooksAsync(AccountScope scope, IReadOnlyList<ListedAddressBookDto> books, IReadOnlyDictionary<string, AddressBookId> ids, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var containers = await new ContainerStore(database, scope, ContainerEntity.AddressBook).MatchAsync(
            [.. books.Select(book => book.RemoteKey)], ids.ToDictionary(pair => pair.Key, pair => pair.Value.Value), now, cancellationToken);
        var chosen = books.FirstOrDefault(book => book.IsDefault)?.RemoteKey;
        foreach (var container in containers.Where(pair => pair.Key != chosen).Select(pair => pair.Value))
        {
            container.Role = null;
        }

        // A role is unique, so whoever loses it gives it up before somebody else gets it.
        await database.SaveChangesAsync(cancellationToken);
        if (chosen is not null)
        {
            containers[chosen].Role = ContainerEntity.Default;
        }

        var listed = containers.Values.Select(container => container.Id).ToHashSet();
        await BooksOf(scope).Where(row => !listed.Contains(row.Id)).ExecuteDeleteAsync(cancellationToken);
        var rows = await BooksOf(scope).AsTracking().ToDictionaryAsync(row => row.Id, cancellationToken);
        foreach (var book in books)
        {
            var id = containers[book.RemoteKey].Id;
            if (!rows.TryGetValue(id, out var row))
            {
                database.AddressBooks.Add(row = new() { AccountId = scope.AccountId.Value, Id = id, Name = book.Name });
            }

            (row.Name, row.Kind, row.IsWritable, row.CardVersion) = (book.Name, book.Kind, book.IsWritable, book.CardVersion);
            (row.OwnerAddress, row.Capabilities) = (book.OwnerAddress, book.Capabilities);
        }

        await database.SaveChangesAsync(cancellationToken);
    }

    public async Task SetDefaultBookAsync(AccountScope scope, AddressBookId? id, CancellationToken cancellationToken)
    {
        var containers = await BooksOf(scope).AsTracking().Select(row => row.Container!).ToListAsync(cancellationToken);
        var chosen = id is { } wanted ? containers.Find(container => container.Id == wanted.Value) ?? throw new ResourceNotFoundException("address book") : null;
        containers.ForEach(container => container.Role = null);

        // A role is unique, so the one gives it up before the other gets it.
        await database.SaveChangesAsync(cancellationToken);
        if (chosen is not null)
        {
            chosen.Role = ContainerEntity.Default;
            await database.SaveChangesAsync(cancellationToken);
        }
    }

    public async Task SetCheckpointAsync(
        AccountScope scope, AddressBookId id, SyncCheckpoint? checkpoint, DateTimeOffset? comparedAt, CancellationToken cancellationToken)
    {
        var text = StoredCheckpoint.Write(checkpoint);
        await BooksOf(scope).Where(row => row.Id == id.Value).ExecuteUpdateAsync(
            set => set.SetProperty(row => row.Checkpoint, text).SetProperty(row => row.ComparedAt, row => comparedAt ?? row.ComparedAt), cancellationToken);
    }

    public async Task<IReadOnlyList<ContactDto>> ListAsync(PrincipalScope scope, IReadOnlyCollection<AddressBookId> books, IReadOnlyList<string> words,
        ContactKind? kind, int skip, int take, CancellationToken cancellationToken, IReadOnlyList<string>? addresses = null, bool byFirstName = false) =>
        await (byFirstName ? ByFirstName(Select(scope, books, words, kind, addresses)).OrderBy(item => item.IsLetter ? 0 : 1).ThenBy(item => item.Name).ThenBy(item => item.Row.SortKey).ThenBy(item => item.Row.Id).Select(item => item.Row)
            : Select(scope, books, words, kind, addresses).OrderBy(row => row.Initial).ThenBy(row => row.SortKey).ThenBy(row => row.Id)).Skip(skip).Take(take)
            .Select(row => new ContactDto(new ContactId(row.Id), new AccountId(row.AccountId), new AddressBookId(row.AddressBookId), row.RemoteKey,
                row.RemoteVersion, null, row.Summary!, row.Change)).ToArrayAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<char, int>> CountByInitialAsync(PrincipalScope scope, IReadOnlyCollection<AddressBookId> books,
        IReadOnlyList<string> words, ContactKind? kind, CancellationToken cancellationToken, IReadOnlyList<string>? addresses = null, bool byFirstName = false)
    {
        if (byFirstName)
        {
            var letters = await ByFirstName(Select(scope, books, words, kind, addresses)).GroupBy(item => item.IsLetter ? item.Name.Substring(0, 1) : "#").Select(group => new { group.Key, Count = group.Count() })
                .ToArrayAsync(cancellationToken);
            return letters.ToDictionary(item => char.ToUpperInvariant(item.Key[0]), item => item.Count);
        }

        var counts = await Select(scope, books, words, kind, addresses).GroupBy(row => row.Initial).Select(group => new { group.Key, Count = group.Count() })
            .ToArrayAsync(cancellationToken);
        return counts.ToDictionary(item => item.Key == NoLetter ? '#' : char.ToUpperInvariant(item.Key), item => item.Count);
    }

    /// <summary>The key has the family name in front and a comma behind it. Whoever has none of both stays as they are.</summary>
    private static IQueryable<NamedContact> ByFirstName(IQueryable<ContactEntity> rows) => rows
        .Select(row => new { Row = row, Name = row.SortKey.Contains(", ") ? row.SortKey.Substring(row.SortKey.IndexOf(", ") + 2) : row.SortKey })
        .Select(item => new NamedContact { Row = item.Row, Name = item.Name, IsLetter = Regex.IsMatch(item.Name, "^[a-z]") });

    private sealed class NamedContact
    {
        public required ContactEntity Row { get; init; }
        public required string Name { get; init; }
        public required bool IsLetter { get; init; }
    }

    public async Task<IReadOnlyList<ContactPhotoDto>> ListPhotosAsync(PrincipalScope scope, int limit, CancellationToken cancellationToken)
    {
        var rows = await database.Contacts.Where(row => row.Account!.PrincipalId == scope.PrincipalId.Value && row.HasPhoto).OrderBy(row => row.Id).Take(limit)
            .Select(row => new { row.Id, row.Summary, row.Change }).ToArrayAsync(cancellationToken);
        return [.. rows.Where(row => row.Summary is { Emails.Count: > 0 }).Select(row => new ContactPhotoDto(new(row.Id), row.Summary!.Emails, row.Change))];
    }

    public async Task<IReadOnlyList<string>> ListBirthdayTextsAsync(PrincipalScope scope, CancellationToken cancellationToken) =>
        await database.Contacts.Where(row => row.Account!.PrincipalId == scope.PrincipalId.Value && row.Raw.Contains("BDAY")).OrderBy(row => row.Id)
            .Select(row => row.Raw).Take(10_000).ToArrayAsync(cancellationToken);

    public Task<ContactDto?> FindAsync(PrincipalScope scope, ContactId id, CancellationToken cancellationToken) =>
        database.Contacts.Where(row => row.Account!.PrincipalId == scope.PrincipalId.Value && row.Id == id.Value && row.Summary != null)
            .Select(row => new ContactDto(new ContactId(row.Id), new AccountId(row.AccountId), new AddressBookId(row.AddressBookId), row.RemoteKey,
                row.RemoteVersion, row.Raw, row.Summary!, row.Change)).SingleOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<string, ContactDto>> FindMembersAsync(
        AccountScope scope, IReadOnlyCollection<string> references, CancellationToken cancellationToken)
    {
        var rows = await Of(scope).Where(row => row.Summary != null && (references.Contains(row.RemoteName) || references.Contains(row.Uid)))
            .Select(row => new
            {
                row.RemoteName, row.Uid,
                Contact = new ContactDto(new ContactId(row.Id), new AccountId(row.AccountId), new AddressBookId(row.AddressBookId), row.RemoteKey,
                    row.RemoteVersion, null, row.Summary!, row.Change)
            }).ToArrayAsync(cancellationToken);
        var result = new Dictionary<string, ContactDto>(StringComparer.Ordinal);
        foreach (var row in rows)
        {
            result[row.RemoteName] = row.Contact;
            if (row.Uid is not null)
            {
                result[row.Uid] = row.Contact;
            }
        }

        return result;
    }

    public async Task<IReadOnlyList<ContactDto>> ListTextsAsync(AccountScope scope, AddressBookId bookId, ContactId? after, int take, CancellationToken cancellationToken)
    {
        var rows = Of(scope).Where(row => row.AddressBookId == bookId.Value && row.Summary != null);
        rows = after is { } last ? rows.Where(row => row.Id > last.Value) : rows;
        return await rows.OrderBy(row => row.Id).Take(take).Select(row => new ContactDto(new ContactId(row.Id), new AccountId(row.AccountId), new AddressBookId(row.AddressBookId),
            row.RemoteKey, row.RemoteVersion, row.Raw, row.Summary!, row.Change)).ToArrayAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<string>> FindUidsAsync(AccountScope scope, AddressBookId bookId, IReadOnlyCollection<string> uids, CancellationToken cancellationToken) =>
        await Of(scope).Where(row => row.AddressBookId == bookId.Value && uids.Contains(row.Uid)).Select(row => row.Uid!).ToArrayAsync(cancellationToken);

    public async Task<IReadOnlyList<CachedObjectVersion>> ListVersionsAsync(
        AccountScope scope, AddressBookId bookId, CancellationToken cancellationToken) =>
        await Of(scope).Where(row => row.AddressBookId == bookId.Value)
            .Select(row => new CachedObjectVersion(row.RemoteKey, row.RemoteVersion)).ToArrayAsync(cancellationToken);

    public async Task<bool> ApplyAsync(AccountScope scope, AddressBookId bookId, IReadOnlyList<IndexedContactDto> contacts,
        IReadOnlyCollection<string> removedKeys, long change, long? unlessChangedAfter, CancellationToken cancellationToken)
    {
        if (!await BooksOf(scope).AnyAsync(row => row.Id == bookId.Value, cancellationToken))
        {
            throw new ResourceNotFoundException("address book");
        }

        var keys = contacts.Select(item => item.RemoteKey).Concat(removedKeys).ToArray();
        var known = await Of(scope).Where(row => row.AddressBookId == bookId.Value && keys.Contains(row.RemoteKey)).AsTracking().ToListAsync(cancellationToken);
        var skipped = unlessChangedAfter is { } limit ? known.Where(row => row.Change > limit).ToHashSet() : [];
        var gone = known.Where(row => removedKeys.Contains(row.RemoteKey) && !skipped.Contains(row)).ToList();
        var fresh = new List<ContactEntity>();
        foreach (var item in contacts.DistinctBy(item => item.RemoteKey, StringComparer.Ordinal))
        {
            var row = known.Find(row => row.RemoteKey == item.RemoteKey);
            if (row is not null && skipped.Contains(row))
            {
                continue;
            }

            if (row is not null && item.Id is { } id && row.Id != id.Value)
            {
                // The synchronisation was faster than the command that made this contact, and gave it an id of its own.
                gone.Add(row);
                row = null;
            }

            if (row is null)
            {
                row = new()
                {
                    AccountId = scope.AccountId.Value, Id = item.Id?.Value ?? Guid.CreateVersion7(), AddressBookId = bookId.Value,
                    RemoteKey = item.RemoteKey, RemoteName = item.RemoteKey[(item.RemoteKey.LastIndexOf('/') + 1)..], Raw = item.Raw, SortKey = "", SearchText = ""
                };
                fresh.Add(row);
            }

            (row.RemoteVersion, row.Raw, row.Uid, row.Summary, row.Change) = (item.RemoteVersion, item.Raw, item.Uid, item.Summary, change);
            (row.Kind, row.HasPhoto, row.SortKey, row.SearchText) = (item.Summary?.Kind, item.Summary?.HasPhoto == true, SearchText.Fold(item.Summary?.SortName ?? ""), item.Summary?.SearchText ?? "");
            row.Initial = row.SortKey.Length != 0 && char.IsAsciiLetterLower(row.SortKey[0]) ? row.SortKey[0] : NoLetter;
        }

        var goneIds = gone.Select(row => row.Id).ToArray();
        await Of(scope).Where(row => goneIds.Contains(row.Id)).ExecuteDeleteAsync(cancellationToken);
        gone.ForEach(row => database.Entry(row).State = EntityState.Detached);
        database.Contacts.AddRange(fresh);
        await database.SaveChangesAsync(cancellationToken);
        return skipped.Count != 0;
    }

    public Task RemoveAsync(AccountScope scope, ContactId id, CancellationToken cancellationToken) =>
        Of(scope).Where(row => row.Id == id.Value).ExecuteDeleteAsync(cancellationToken);

    private IQueryable<ContactEntity> Select(
        PrincipalScope scope, IReadOnlyCollection<AddressBookId> books, IReadOnlyList<string> words, ContactKind? kind, IReadOnlyList<string>? addresses)
    {
        var ids = books.Select(id => id.Value).ToArray();
        var rows = database.Contacts.Where(row => row.Account!.PrincipalId == scope.PrincipalId.Value && ids.Contains(row.AddressBookId) && row.Kind != null);
        rows = kind is { } wanted ? rows.Where(row => row.Kind == wanted) : rows;
        if (addresses is not null)
        {
            // Every address of a contact has a line of its own in the text for the search. Distribution lists have those of their members there.
            var lines = addresses.Select(address => $"\n{address}\n").ToArray();
            rows = rows.Where(row => row.Kind != ContactKind.List && lines.Any(line => ("\n" + row.SearchText + "\n").Contains(line)));
        }

        return words.Aggregate(rows, (current, word) => current.Where(row => row.SearchText.Contains(word)));
    }

    private IQueryable<AddressBookEntity> BooksOf(AccountScope scope) =>
        database.AddressBooks.Where(row => row.AccountId == scope.AccountId.Value && row.Account!.PrincipalId == scope.PrincipalId.Value);

    private IQueryable<ContactEntity> Of(AccountScope scope) =>
        database.Contacts.Where(row => row.AccountId == scope.AccountId.Value && row.Account!.PrincipalId == scope.PrincipalId.Value);
}
