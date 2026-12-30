using Cowlook.Contracts;
using Model = Cowlook.Core.Contacts;

namespace Cowlook.Server.Services.Groupware;

/// <summary>Everything a card says, as the API shows it.</summary>
internal static class ContactDescription
{
    public static ContactDetail Create(ContactSummary summary, Model.Contact contact, IReadOnlyList<ContactMember> members) => new(summary,
        contact.Name is { IsEmpty: false } name ? new(name.Given, name.Family, name.Additional, name.Prefix, name.Suffix) : null, contact.Nickname,
        [.. contact.Emails.Select(email => new ContactEmail(email.Address, email.Use.ToName(), email.IsPreferred, email.Label))],
        [.. contact.Phones.Select(phone => new ContactPhone(phone.Number, phone.Kind.ToName(), phone.Use.ToName(), phone.IsPreferred, phone.Label))],
        contact.Organization?.Name, contact.Organization?.Units is [var unit, ..] ? unit : null, contact.JobTitle, contact.Note, contact.Categories, members,
        contact.LastModifiedAt?.ToDateTimeOffset(),
        [.. contact.Addresses.Select(address => new ContactAddress(address.Street, address.PostalCode, address.City, address.Region, address.Country, address.PostOfficeBox, address.Extension,
            address.Use.ToName(), address.IsPreferred, address.Label))],
        contact.Birthday is { } birthday ? new(birthday.Month, birthday.Day, birthday.Year) : null,
        [.. contact.WebAddresses.Select(page => new ContactWebAddress(page.Address, page.Use.ToName(), page.IsPreferred, page.Label))]);
}
