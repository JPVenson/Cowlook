namespace Cowlook.Core.Contacts;

/// <summary>A new contact. A missing member means "none".</summary>
public sealed record ContactDraft
{
    public required string Uid { get; init; }

    public required string DisplayName { get; init; }

    public ContactName? Name { get; init; }

    public IReadOnlyList<ContactEmail> Emails { get; init; } = [];

    public IReadOnlyList<ContactPhone> Phones { get; init; } = [];

    public IReadOnlyList<ContactAddress> Addresses { get; init; } = [];

    public IReadOnlyList<ContactWebAddress> WebAddresses { get; init; } = [];

    public ContactBirthday? Birthday { get; init; }

    public ContactOrganization? Organization { get; init; }

    public string? JobTitle { get; init; }

    public string? Note { get; init; }

    /// <summary>JPEG or PNG.</summary>
    public byte[]? Photo { get; init; }
}
