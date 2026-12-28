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

    /// <summary>Only used for somebody without any other name, such as a company.</summary>
    public string DisplayName { get; set; } = "";
    public string Company { get; set; } = "";
    public string Department { get; set; } = "";
    public string JobTitle { get; set; } = "";
    public string Notes { get; set; } = "";
    public List<ContactFormLine> Emails { get; init; } = [];
    public List<ContactFormLine> Phones { get; init; } = [];

    /// <summary>The server needs one of these to have something to show.</summary>
    public bool HasName => new[] { Prefix, Given, Additional, Family, Suffix, DisplayName, Company }.Any(text => !string.IsNullOrWhiteSpace(text)) || ToEmails().Count > 0;

    public static ContactForm From(ContactDetail contact) => new()
    {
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
        Phones = [.. contact.Phones.Select(phone => new ContactFormLine { Text = phone.Number, Kind = phone.Kind, Use = phone.Use, IsPreferred = phone.IsPreferred, Label = phone.Label })]
    };

    public ContactDraft ToDraft() => new(ToName(), Clean(DisplayName), ToEmails(), ToPhones(), Clean(Company), Clean(Department), Clean(JobTitle), Clean(Notes));

    /// <summary>Only what is different from before, so that a change made elsewhere stays. Null if nothing is.</summary>
    public ContactChangeRequest? ToChange(ContactDetail before)
    {
        var old = From(before);
        var (name, emails, phones) = (ToName() ?? new(), ToEmails(), ToPhones());
        var change = new ContactChangeRequest(
            name == (old.ToName() ?? new()) ? null : name,
            Clean(DisplayName) is { } display && display != before.Summary.DisplayName ? display : null,
            emails.SequenceEqual(old.ToEmails()) ? null : emails,
            phones.SequenceEqual(old.ToPhones()) ? null : phones,
            Changed(Company, old.Company), Changed(Department, old.Department), Changed(JobTitle, old.JobTitle), Changed(Notes, old.Notes));
        return change == new ContactChangeRequest() ? null : change;
    }

    private static string? Changed(string now, string before) => now.Trim() == before.Trim() ? null : now.Trim();

    private static string? Clean(string text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private ContactName? ToName() => new ContactName(Clean(Given), Clean(Family), Clean(Additional), Clean(Prefix), Clean(Suffix)) is var name && name == new ContactName() ? null : name;

    private IReadOnlyList<ContactEmail> ToEmails() =>
        [.. Emails.Where(line => !string.IsNullOrWhiteSpace(line.Text)).Select(line => new ContactEmail(line.Text.Trim(), line.Use, line.IsPreferred, line.Label))];

    private IReadOnlyList<ContactPhone> ToPhones() =>
        [.. Phones.Where(line => !string.IsNullOrWhiteSpace(line.Text)).Select(line => new ContactPhone(line.Text.Trim(), line.Kind, line.Use, line.IsPreferred, line.Label))];
}
