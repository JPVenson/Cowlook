using Cowlook.Contracts;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Mail;
using Cowlook.Core.Providers;
using Cowlook.Core.Repositories;
using NodaTime;
using Model = Cowlook.Core.Contacts;

namespace Cowlook.Server.Services.Groupware;

/// <summary>Adds contacts to an address book of the server and to the cache, for the form and for files. It works inside of a job of the account.</summary>
internal sealed class ContactWriter(IContactRepository contacts, GroupwareStore store, ContactIndexer indexer, Model.IContactCardEditor editor, TimeProvider clock)
{
    /// <exception cref="GroupwareRefusedException">There is something else under this id.</exception>
    public async Task CreateAsync(Model.IContactsProvider provider, AccountScope account, AddressBookDto book, Guid id, string raw)
    {
        var result = await provider.CreateAsync(new(book.Listed.RemoteKey, id.ToString("D"), PayloadFormat.VCard, raw), CancellationToken.None);
        if (result.Current is not { } stored || (result.Outcome == WriteOutcome.AlreadyExists && indexer.Parse(stored.Raw)?.Uid != id.ToString("D")))
        {
            throw new GroupwareRefusedException(ProblemCodes.AlreadyExists);
        }

        await StoreAsync(account, book.Id, [indexer.Index(stored, new(id))]);
    }

    /// <summary>Takes over a contact of another address book with everything in it. One from a try that was interrupted is replaced.</summary>
    public async Task TakeOverAsync(Model.IContactsProvider provider, AccountScope account, AddressBookDto book, Guid id, string raw)
    {
        var result = await provider.CreateAsync(new(book.Listed.RemoteKey, id.ToString("D"), PayloadFormat.VCard, raw), CancellationToken.None);
        if (result is { Outcome: WriteOutcome.AlreadyExists, Current: { } former } && former.Key.Contains(id.ToString("D"), StringComparison.OrdinalIgnoreCase))
        {
            result = await provider.UpdateAsync(former with { Raw = raw }, CancellationToken.None);
        }

        if (result is not { Outcome: WriteOutcome.Applied or WriteOutcome.Unconfirmed, Current: { } stored })
        {
            throw new GroupwareRefusedException(ProblemCodes.AlreadyExists);
        }

        await StoreAsync(account, book.Id, [indexer.Index(stored, new(id))]);
    }

    public Task StoreAsync(AccountScope account, AddressBookId book, IReadOnlyList<IndexedContactDto> stored) => store.ChangeAsync(account, StateTypes.Contact, [book.Value],
        change => contacts.ApplyAsync(account, book, stored, [], change, null, CancellationToken.None), CancellationToken.None);

    /// <summary>
    /// The contacts of the book behind the addresses. SOGo keeps only members that are contacts of the same book, and a card names nobody else
    /// either, so whoever is missing there is added.
    /// </summary>
    /// <param name="existing">Who is in the list. Members without an address cannot be named in the request and stay.</param>
    public async Task<IReadOnlyList<Model.ContactMember>> FindMembersAsync(Model.IContactsProvider provider, AccountScope account, AddressBookDto book,
        IReadOnlyList<ContactMemberDraft> wanted, IReadOnlyList<Model.ContactMember> existing)
    {
        var scope = new PrincipalScope(account.PrincipalId);
        var behind = await contacts.FindMembersAsync(account, [.. existing.Select(ReferenceOf).OfType<string>()], CancellationToken.None);
        var known = existing.Select(member => (Member: member, Address: member.Address ?? (ReferenceOf(member) is { } reference && behind.GetValueOrDefault(reference)?.Summary.Emails is [var first, ..] ? first : null))).ToList();
        var members = known.Where(item => item.Address is null).Select(item => item.Member).ToList();
        foreach (var person in wanted.DistinctBy(person => person.Address.Trim(), StringComparer.OrdinalIgnoreCase))
        {
            var address = person.Address.Trim();
            if (known.Find(item => address.Equals(item.Address, StringComparison.OrdinalIgnoreCase)).Member is { } member)
            {
                members.Add(member);
                continue;
            }

            var id = (await contacts.ListAsync(scope, [book.Id], [SearchText.Fold(address)], null, 0, 20, CancellationToken.None))
                .FirstOrDefault(contact => contact.Summary.Kind != Model.ContactKind.List && contact.Summary.Emails.Contains(address, StringComparer.OrdinalIgnoreCase))?.Id
                ?? await AddPersonAsync(provider, account, book, person.Name, address);
            members.Add(NameMember(provider, (await contacts.FindAsync(scope, id, CancellationToken.None))!, address));
        }

        return members;
    }

    /// <summary>By what a list says about a member: the last part of the key, or the UID.</summary>
    public static string? ReferenceOf(Model.ContactMember member) => member.Reference is not { } reference ? null
        : UidKey.From(reference.StartsWith("urn:uuid:", StringComparison.OrdinalIgnoreCase) ? reference["urn:uuid:".Length..] : reference[(reference.LastIndexOf('/') + 1)..]);

    private Model.ContactMember NameMember(Model.IContactsProvider provider, ContactDto contact, string address) => provider.ListFormat == Model.ContactListFormat.SogoList
        ? new(address, contact.Summary.DisplayName, Uri.UnescapeDataString(contact.RemoteKey[(contact.RemoteKey.LastIndexOf('/') + 1)..]))
        : indexer.Parse(contact.Raw!)?.Uid is { } uid ? new(null, null, uid) : new(address, null, null);

    private async Task<ContactId> AddPersonAsync(Model.IContactsProvider provider, AccountScope account, AddressBookDto book, string? name, string address)
    {
        var id = Guid.CreateVersion7();
        var parts = ContactName.Guess(name);
        await CreateAsync(provider, account, book, id, editor.Create(new()
        {
            Uid = id.ToString("D"), DisplayName = string.IsNullOrWhiteSpace(name) ? address : name.Trim(), Name = parts is null ? null : new(parts.Family, parts.Given, null, null, null),
            Emails = [new(address, Model.ContactValueUse.Other, IsPreferred: false, null)]
        }, book.Listed.CardVersion, Instant.FromDateTimeOffset(clock.GetUtcNow())));
        return new(id);
    }
}
