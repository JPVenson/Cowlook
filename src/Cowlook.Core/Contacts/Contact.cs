using NodaTime;

namespace Cowlook.Core.Contacts;

public sealed record Contact
{
    public string? Uid { get; init; }

    public ContactKind Kind { get; init; }

    /// <summary>The name as it is shown. Never empty if the contact has any name, organisation or address.</summary>
    public required string DisplayName { get; init; }

    public ContactName? Name { get; init; }

    public string? Nickname { get; init; }

    public IReadOnlyList<ContactEmail> Emails { get; init; } = [];

    public IReadOnlyList<ContactPhone> Phones { get; init; } = [];

    public IReadOnlyList<ContactAddress> Addresses { get; init; } = [];

    public IReadOnlyList<ContactWebAddress> WebAddresses { get; init; } = [];

    public ContactBirthday? Birthday { get; init; }

    public ContactOrganization? Organization { get; init; }

    public string? JobTitle { get; init; }

    public string? Note { get; init; }

    public ContactPhoto? Photo { get; init; }

    public IReadOnlyList<string> Categories { get; init; } = [];

    /// <summary>Only for a <see cref="ContactKind.List"/>.</summary>
    public IReadOnlyList<ContactMember> Members { get; init; } = [];

    public Instant? LastModifiedAt { get; init; }
}
