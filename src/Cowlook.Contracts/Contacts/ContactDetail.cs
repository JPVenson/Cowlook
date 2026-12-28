namespace Cowlook.Contracts;

/// <param name="Members">Only for a list.</param>
/// <param name="Addresses">Postal addresses. An answer of the server always has the list, even if it is empty.</param>
/// <param name="WebAddresses">Like <paramref name="Addresses"/>.</param>
public sealed record ContactDetail(
    ContactSummary Summary,
    ContactName? Name,
    string? Nickname,
    IReadOnlyList<ContactEmail> Emails,
    IReadOnlyList<ContactPhone> Phones,
    string? Company,
    string? Department,
    string? JobTitle,
    string? Notes,
    IReadOnlyList<string> Categories,
    IReadOnlyList<ContactMember> Members,
    DateTimeOffset? ChangedAt,
    IReadOnlyList<ContactAddress>? Addresses = null,
    ContactBirthday? Birthday = null,
    IReadOnlyList<ContactWebAddress>? WebAddresses = null);
