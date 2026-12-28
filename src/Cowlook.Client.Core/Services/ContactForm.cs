using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <summary>What somebody types about a person. It can be changed freely and becomes a request in the end.</summary>
public sealed class ContactForm
{
    public string Prefix { get; set; } = "";
    public string Given { get; set; } = "";
    public string Additional { get; set; } = "";
    public string Family { get; set; } = "";
    public string Suffix { get; set; } = "";

    /// <summary>A new picture that is not stored yet.</summary>
    public byte[]? Photo { get; set; }

    /// <summary>The stored picture goes.</summary>
    public bool RemovesPhoto { get; set; }

    /// <summary>A distribution list has only a display name, members and notes.</summary>
    public bool IsList { get; init; }

    /// <summary>Who is in the list. Whoever has no address does not appear here and stays in it.</summary>
    public IReadOnlyList<MailAddress> Members { get; set; } = [];

    /// <summary>Only used for somebody without any other name, such as a company.</summary>
    public string DisplayName { get; set; } = "";
    public string Company { get; set; } = "";
    public string Department { get; set; } = "";
    public string JobTitle { get; set; } = "";
    public string Notes { get; set; } = "";
    public List<ContactFormLine> Emails { get; init; } = [];
    public List<ContactFormLine> Phones { get; init; } = [];
    public List<ContactFormAddress> Addresses { get; init; } = [];
    public List<ContactFormLine> WebAddresses { get; init; } = [];
    public int? BirthDay { get; set; }
    public int? BirthMonth { get; set; }

    /// <summary>Many people know only the day.</summary>
    public int? BirthYear { get; set; }

    /// <summary>False for a day without a month, or one that does not exist. The 29th of February counts if nobody knows the year.</summary>
    public bool IsBirthdayValid => (BirthDay, BirthMonth, BirthYear) switch
    {
        (null, null, null) => true,
        ({ } day, { } month and >= 1 and <= 12, null or (>= 1 and <= 9999)) => day >= 1 && day <= DateTime.DaysInMonth(BirthYear ?? 2024, month),
        _ => false
    };

    /// <summary>The server needs one of these to have something to show.</summary>
    public bool HasName => IsList ? !string.IsNullOrWhiteSpace(DisplayName) : new[] { Prefix, Given, Additional, Family, Suffix, DisplayName, Company }.Any(text => !string.IsNullOrWhiteSpace(text)) || ToEmails().Count > 0;

    /// <summary>Begins with what a mail tells about its sender.</summary>
    public static ContactForm From(MailAddress person)
    {
        // Whoever is called otherwise corrects it in the form.
        var name = ContactName.Guess(person.Name);
        return new() { Given = name?.Given ?? "", Family = name?.Family ?? "", Emails = [new() { Text = person.Address, Use = "other" }] };
    }

    public static ContactForm From(ContactDetail contact) => new()
    {
        IsList = contact.Summary.Kind == "list",
        Members = [.. contact.Members.Where(member => member.Address is not null).Select(member => new MailAddress(member.Name, member.Address!))],
        Prefix = contact.Name?.Prefix ?? "",
        Given = contact.Name?.Given ?? "",
        Additional = contact.Name?.Additional ?? "",
        Family = contact.Name?.Family ?? "",
        Suffix = contact.Name?.Suffix ?? "",
        DisplayName = contact.Summary.DisplayName,
        Company = contact.Company ?? "",
        Department = contact.Department ?? "",
        JobTitle = contact.JobTitle ?? "",
        Notes = contact.Notes ?? "",
        Emails = [.. contact.Emails.Select(email => new ContactFormLine { Text = email.Address, Use = email.Use, IsPreferred = email.IsPreferred, Label = email.Label })],
        Phones = [.. contact.Phones.Select(phone => new ContactFormLine { Text = phone.Number, Kind = phone.Kind, Use = phone.Use, IsPreferred = phone.IsPreferred, Label = phone.Label })],
        Addresses = [.. (contact.Addresses ?? []).Select(ContactFormAddress.From)],
        WebAddresses = [.. (contact.WebAddresses ?? []).Select(page => new ContactFormLine { Text = page.Address, Stored = page.Address, Use = page.Use, IsPreferred = page.IsPreferred, Label = page.Label })],
        BirthDay = contact.Birthday?.Day,
        BirthMonth = contact.Birthday?.Month,
        BirthYear = contact.Birthday?.Year
    };

    public ContactDraft ToDraft() => IsList ? new(DisplayName: Clean(DisplayName), Notes: Clean(Notes), Members: ToMembers()) : new(ToName(), Clean(DisplayName), ToEmails(), ToPhones(), Clean(Company), Clean(Department), Clean(JobTitle), Clean(Notes), ToAddresses(), ToBirthday(), Photo: Photo, WebAddresses: ToWebAddresses());

    /// <summary>Only what is different from before, so that a change made elsewhere stays. Null if nothing is.</summary>
    public ContactChangeRequest? ToChange(ContactDetail before)
    {
        var old = From(before);
        if (IsList)
        {
            var isSame = Members.Select(member => member.Address).ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(old.Members.Select(member => member.Address));
            var list = new ContactChangeRequest(DisplayName: Changed(DisplayName, old.DisplayName), Notes: Changed(Notes, old.Notes), Members: isSame ? null : ToMembers());
            return list == new ContactChangeRequest() ? null : list;
        }

        var (name, emails, phones, addresses, pages, birthday) = (ToName() ?? new(), ToEmails(), ToPhones(), ToAddresses(), ToWebAddresses(), ToBirthday());
        var change = new ContactChangeRequest(
            name == (old.ToName() ?? new()) ? null : name,
            Clean(DisplayName) is { } display && display != before.Summary.DisplayName ? display : null,
            emails.SequenceEqual(old.ToEmails()) ? null : emails,
            phones.SequenceEqual(old.ToPhones()) ? null : phones,
            Changed(Company, old.Company), Changed(Department, old.Department), Changed(JobTitle, old.JobTitle), Changed(Notes, old.Notes),
            Addresses: addresses.SequenceEqual(old.ToAddresses()) ? null : addresses, Birthday: birthday == before.Birthday ? null : birthday,
            RemoveBirthday: birthday is null && before.Birthday is not null, RemovePhoto: RemovesPhoto && Photo is null && before.Summary.HasPhoto, Photo: Photo,
            WebAddresses: pages.SequenceEqual(old.ToWebAddresses()) ? null : pages);
        return change == new ContactChangeRequest() ? null : change;
    }

    /// <summary>The address as it is sent, or null if this is none.</summary>
    public static string? ToWebAddress(ContactFormLine line) => line.Text.Trim() is var text && text == line.Stored?.Trim() ? line.Stored : ContactWebAddress.Normalize(text);

    private IReadOnlyList<ContactWebAddress> ToWebAddresses() =>
        [.. WebAddresses.Where(line => !string.IsNullOrWhiteSpace(line.Text)).Select(line => new ContactWebAddress(ToWebAddress(line) ?? line.Text.Trim(), line.Use, line.IsPreferred, line.Label))];

    private IReadOnlyList<ContactMemberDraft> ToMembers() => [.. Members.Select(member => new ContactMemberDraft(Clean(member.Name ?? ""), member.Address))];

    private static string? Changed(string now, string before) => now.Trim() == before.Trim() ? null : now.Trim();

    private static string? Clean(string text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private ContactName? ToName() => new ContactName(Clean(Given), Clean(Family), Clean(Additional), Clean(Prefix), Clean(Suffix)) is var name && name == new ContactName() ? null : name;

    private IReadOnlyList<ContactAddress> ToAddresses() => [.. Addresses.Select(address => address.ToAddress()).OfType<ContactAddress>()];

    private ContactBirthday? ToBirthday() => (BirthMonth, BirthDay) is ({ } month, { } day) ? new(month, day, BirthYear) : null;

    private IReadOnlyList<ContactEmail> ToEmails() =>
        [.. Emails.Where(line => !string.IsNullOrWhiteSpace(line.Text)).Select(line => new ContactEmail(line.Text.Trim(), line.Use, line.IsPreferred, line.Label))];

    private IReadOnlyList<ContactPhone> ToPhones() =>
        [.. Phones.Where(line => !string.IsNullOrWhiteSpace(line.Text)).Select(line => new ContactPhone(line.Text.Trim(), line.Kind, line.Use, line.IsPreferred, line.Label))];
}
