namespace Cowlook.Contracts;

/// <param name="Members">Only for a list.</param>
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
    DateTimeOffset? ChangedAt);
