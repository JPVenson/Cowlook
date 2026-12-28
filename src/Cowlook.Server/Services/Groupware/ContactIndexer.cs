using Cowlook.Core.Calendar;
using Cowlook.Core.Contacts;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Mail;
using Cowlook.Core.Providers;
using Cowlook.Core.Repositories;

namespace Cowlook.Server.Services.Groupware;

/// <summary>Reads from the text of a contact what lists and suggestions need.</summary>
internal sealed class ContactIndexer(IContactCardParser parser)
{
    public Contact? Parse(string raw) => parser.Parse(raw, ParseLimits.Stored) is { Status: ParseStatus.Ok or ParseStatus.Partial, Contact: { } contact } ? contact : null;

    public byte[]? ReadPhoto(string raw) => parser.ReadPhoto(raw, ParseLimits.Stored);

    /// <param name="id">The id the contact has to get, or null.</param>
    public IndexedContactDto Index(RemoteObject item, ContactId? id)
    {
        var raw = item.Raw.Replace("\0", "", StringComparison.Ordinal);
        var contact = Parse(raw);
        return new(id, item.Key, item.Version, raw, contact?.Uid is { } uid ? UidKey.From(uid) : null, contact is null ? null : Summarize(contact));
    }

    private static ContactSummaryDto Summarize(Contact contact)
    {
        string?[] texts =
        [
            contact.DisplayName, contact.Name?.Given, contact.Name?.Family, contact.Name?.Additional, contact.Nickname, contact.Organization?.Name,
            contact.JobTitle, contact.Note, .. contact.Organization?.Units ?? [], .. contact.Emails.Select(email => email.Address),
            .. contact.Phones.Select(phone => phone.Number), .. contact.Phones.Select(phone => string.Concat(phone.Number.Where(char.IsAsciiDigit))),
            .. contact.Addresses.SelectMany(address => new[] { address.Street, address.PostalCode, address.City, address.Region, address.Country }),
            .. contact.Members.SelectMany(member => new[] { member.Name, member.Address })
        ];
        return new(contact.Kind, contact.DisplayName, ToSortName(contact),
            [.. contact.Emails.OrderByDescending(email => email.IsPreferred).Select(email => email.Address)],
            (contact.Phones.FirstOrDefault(phone => phone.IsPreferred) ?? contact.Phones.FirstOrDefault(phone => phone.Kind != PhoneKind.Fax))?.Number,
            contact.Organization?.Name, contact.JobTitle, contact.Members.Count, contact.Photo?.InlineLength is not null,
            SearchText.Fold(string.Join('\n', texts.Where(text => !string.IsNullOrWhiteSpace(text)))));
    }

    private static string ToSortName(Contact contact) => contact.Name is { Family.Length: > 0 } name
        ? string.IsNullOrEmpty(name.Given) ? name.Family : $"{name.Family}, {name.Given}"
        : contact.DisplayName;
}
