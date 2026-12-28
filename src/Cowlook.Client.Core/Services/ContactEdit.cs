using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <summary>What a change makes of a contact, to show it before the server has answered.</summary>
public static class ContactEdit
{
    public static ContactDetail Create(Guid id, AddressBookSummary book, ContactDraft draft)
    {
        var name = draft.DisplayName ?? Join(draft.Name) ?? draft.Company ?? Preferred(draft.Emails) ?? "";
        var summary = new ContactSummary(id, book.Id, book.AccountId, "person", name, name, Preferred(draft.Emails), Preferred(draft.Phones), draft.Company, draft.JobTitle, null, HasPhoto: false, CanEdit: true, "");
        return new(summary, draft.Name, null, draft.Emails ?? [], draft.Phones ?? [], draft.Company, draft.Department, draft.JobTitle, draft.Notes, [], [], null, draft.Addresses ?? [], draft.Birthday);
    }

    public static ContactDetail Apply(ContactDetail contact, ContactChangeRequest change)
    {
        var (emails, phones, company, title) = (change.Emails ?? contact.Emails, change.Phones ?? contact.Phones, Text(change.Company, contact.Company), Text(change.JobTitle, contact.JobTitle));

        // A display name that was made of the old name follows the new one. The server does the same.
        var display = change.DisplayName ?? (change.Name is not null && Join(contact.Name) == contact.Summary.DisplayName ? Join(change.Name) : null) ?? contact.Summary.DisplayName;
        return contact with
        {
            Summary = contact.Summary with { DisplayName = display, Email = Preferred(emails), Phone = Preferred(phones), Company = company, JobTitle = title, HasPhoto = contact.Summary.HasPhoto && !change.RemovePhoto },
            Name = change.Name ?? contact.Name,
            Emails = emails,
            Phones = phones,
            Company = company,
            Department = Text(change.Department, contact.Department),
            JobTitle = title,
            Notes = Text(change.Notes, contact.Notes),
            Addresses = change.Addresses ?? contact.Addresses,
            Birthday = change.RemoveBirthday ? null : change.Birthday ?? contact.Birthday
        };
    }

    /// <summary>Whether everything a change touches is still as the person saw it.</summary>
    public static bool FitsOn(ContactChangeRequest change, ContactDetail seen, ContactDetail now) =>
        (change.Name is null || seen.Name == now.Name)
        && (change.DisplayName is null || seen.Summary.DisplayName == now.Summary.DisplayName)
        && (change.Emails is null || seen.Emails.SequenceEqual(now.Emails))
        && (change.Phones is null || seen.Phones.SequenceEqual(now.Phones))
        && (change.Company is null || seen.Company == now.Company)
        && (change.Department is null || seen.Department == now.Department)
        && (change.JobTitle is null || seen.JobTitle == now.JobTitle)
        && (change.Notes is null || seen.Notes == now.Notes)
        && (change.Addresses is null || (seen.Addresses ?? []).SequenceEqual(now.Addresses ?? []))
        && ((change.Birthday is null && !change.RemoveBirthday) || seen.Birthday == now.Birthday);

    private static string? Text(string? change, string? before) => change is null ? before : change.Length == 0 ? null : change;

    private static string? Join(ContactName? name) => name is null ? null
        : string.Join(' ', new[] { name.Prefix, name.Given, name.Additional, name.Family, name.Suffix }.Where(part => !string.IsNullOrEmpty(part))) is { Length: > 0 } text ? text : null;

    private static string? Preferred(IReadOnlyList<ContactEmail>? emails) => emails?.OrderByDescending(email => email.IsPreferred).FirstOrDefault()?.Address;

    private static string? Preferred(IReadOnlyList<ContactPhone>? phones) => phones?.OrderByDescending(phone => phone.IsPreferred).FirstOrDefault()?.Number;
}
