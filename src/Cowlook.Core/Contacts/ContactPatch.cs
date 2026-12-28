using Cowlook.Core.Calendar;

namespace Cowlook.Core.Contacts;

/// <summary>The fields of a contact that change. A member that is null leaves its field alone.</summary>
public sealed record ContactPatch
{
    public string? DisplayName { get; init; }

    public Change<ContactName?>? Name { get; init; }

    /// <summary>The whole list. Entries that did not change keep their line.</summary>
    public IReadOnlyList<ContactEmail>? Emails { get; init; }

    /// <summary>The whole list. Entries that did not change keep their line.</summary>
    public IReadOnlyList<ContactPhone>? Phones { get; init; }

    /// <summary>The whole list. Entries that did not change keep their line.</summary>
    public IReadOnlyList<ContactAddress>? Addresses { get; init; }

    /// <summary>The whole list. Entries that did not change keep their line.</summary>
    public IReadOnlyList<ContactWebAddress>? WebAddresses { get; init; }

    public Change<ContactBirthday?>? Birthday { get; init; }

    public Change<ContactOrganization?>? Organization { get; init; }

    public Change<string?>? JobTitle { get; init; }

    public Change<string?>? Note { get; init; }

    /// <summary>Everybody in a distribution list. Members that stay keep their line.</summary>
    public IReadOnlyList<ContactMember>? Members { get; init; }

    /// <summary>Another picture, as JPEG or PNG.</summary>
    public byte[]? Photo { get; init; }

    /// <summary>Removes the picture.</summary>
    public bool RemovePhoto { get; init; }
}
