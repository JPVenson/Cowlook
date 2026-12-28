using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <summary>Changes a contact. A missing member stays as it is; an empty text or list clears the field.</summary>
/// <param name="Name">All parts of the name. If the display name was made from the old one, it follows.</param>
/// <param name="Emails">The whole list.</param>
/// <param name="Phones">The whole list.</param>
/// <param name="Addresses">The whole list.</param>
/// <param name="Photo">Another picture as JPEG or PNG, at most 64 KiB.</param>
/// <param name="WebAddresses">The whole list.</param>
/// <param name="Members">Everybody in a distribution list who has an address. Of a list only this, the display name and the notes can change.</param>
public sealed record ContactChangeRequest(
    ContactName? Name = null,
    [DisplayText(255)] string? DisplayName = null,
    [ItemCount(50)] IReadOnlyList<ContactEmail>? Emails = null,
    [ItemCount(50)] IReadOnlyList<ContactPhone>? Phones = null,
    [StringLength(255)] string? Company = null,
    [StringLength(255)] string? Department = null,
    [StringLength(255)] string? JobTitle = null,
    [StringLength(16_000)] string? Notes = null,
    bool RemovePhoto = false,
    [ItemCount(20)] IReadOnlyList<ContactAddress>? Addresses = null,
    ContactBirthday? Birthday = null,
    bool RemoveBirthday = false,
    [ItemCount(200)] IReadOnlyList<ContactMemberDraft>? Members = null,
    [ItemCount(64 * 1024)] byte[]? Photo = null,
    [ItemCount(20)] IReadOnlyList<ContactWebAddress>? WebAddresses = null);
