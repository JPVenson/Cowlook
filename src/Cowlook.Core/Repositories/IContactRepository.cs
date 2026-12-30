using Cowlook.Core.Contacts;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Providers;

namespace Cowlook.Core.Repositories;

/// <summary>Address books and what is in them.</summary>
public interface IContactRepository
{
    /// <summary>Every address book of the person in display order.</summary>
    Task<IReadOnlyList<AddressBookDto>> ListBooksAsync(PrincipalScope scope, CancellationToken cancellationToken);

    /// <summary>Makes the address books those the server has listed.</summary>
    /// <param name="ids">Ids that new address books have to get, by key. The others get one of their own.</param>
    Task ReplaceBooksAsync(AccountScope scope, IReadOnlyList<ListedAddressBookDto> books, IReadOnlyDictionary<string, AddressBookId> ids, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>New contacts belong to this one from now on. The choice survives a purge of the cache.</summary>
    /// <param name="id">Null if the default is in another account.</param>
    Task SetDefaultBookAsync(AccountScope scope, AddressBookId? id, CancellationToken cancellationToken);

    /// <param name="checkpoint">Null makes the next pass compare everything.</param>
    /// <param name="comparedAt">Null keeps the stored time.</param>
    Task SetCheckpointAsync(
        AccountScope scope, AddressBookId id, SyncCheckpoint? checkpoint, DateTimeOffset? comparedAt, CancellationToken cancellationToken);

    /// <summary>Contacts without their text, in the order of their names.</summary>
    /// <param name="words">Folded words that all have to occur.</param>
    /// <param name="addresses">Folded mail addresses, one of which the contact has to have. Null for everybody.</param>
    /// <param name="byFirstName">Ann Zimmer before Ben Adler. Otherwise the family names count.</param>
    Task<IReadOnlyList<ContactDto>> ListAsync(PrincipalScope scope, IReadOnlyCollection<AddressBookId> books, IReadOnlyList<string> words,
        ContactKind? kind, int skip, int take, CancellationToken cancellationToken, IReadOnlyList<string>? addresses = null, bool byFirstName = false);

    /// <summary>How many contacts of the same selection begin with each letter. Everything else counts for <c>#</c>.</summary>
    Task<IReadOnlyDictionary<char, int>> CountByInitialAsync(PrincipalScope scope, IReadOnlyCollection<AddressBookId> books,
        IReadOnlyList<string> words, ContactKind? kind, CancellationToken cancellationToken, IReadOnlyList<string>? addresses = null, bool byFirstName = false);

    /// <summary>Everybody with a picture and an address.</summary>
    Task<IReadOnlyList<ContactPhotoDto>> ListPhotosAsync(PrincipalScope scope, int limit, CancellationToken cancellationToken);

    /// <summary>The text of everybody whose card says something about a birthday.</summary>
    Task<IReadOnlyList<string>> ListBirthdayTextsAsync(PrincipalScope scope, CancellationToken cancellationToken);

    Task<ContactDto?> FindAsync(PrincipalScope scope, ContactId id, CancellationToken cancellationToken);

    /// <summary>Finds contacts by what a distribution list says about its members: the last part of the key, or the UID.</summary>
    Task<IReadOnlyDictionary<string, ContactDto>> FindMembersAsync(
        AccountScope scope, IReadOnlyCollection<string> references, CancellationToken cancellationToken);

    /// <summary>Contacts and lists with their text, in the order of their ids.</summary>
    /// <param name="after">The last one of the page before, or null to begin.</param>
    Task<IReadOnlyList<ContactDto>> ListTextsAsync(AccountScope scope, AddressBookId bookId, ContactId? after, int take, CancellationToken cancellationToken);

    /// <summary>Which of these UIDs the address book has.</summary>
    /// <param name="uids">Shortened by <see cref="UidKey"/>.</param>
    Task<IReadOnlyList<string>> FindUidsAsync(AccountScope scope, AddressBookId bookId, IReadOnlyCollection<string> uids, CancellationToken cancellationToken);

    /// <summary>What a synchronisation compares with the server.</summary>
    Task<IReadOnlyList<CachedObjectVersion>> ListVersionsAsync(AccountScope scope, AddressBookId bookId, CancellationToken cancellationToken);

    /// <inheritdoc cref="ICalendarItemRepository.ApplyAsync"/>
    /// <returns>Whether something was left out, so that the address book has to be compared once more.</returns>
    Task<bool> ApplyAsync(AccountScope scope, AddressBookId bookId, IReadOnlyList<IndexedContactDto> contacts, IReadOnlyCollection<string> removedKeys,
        long change, long? unlessChangedAfter, CancellationToken cancellationToken);

    Task RemoveAsync(AccountScope scope, ContactId id, CancellationToken cancellationToken);
}
