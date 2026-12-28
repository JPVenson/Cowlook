using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <summary>A new contact. At least a name, a company or an address is needed.</summary>
/// <param name="Photo">A small picture as JPEG or PNG, at most 64 KiB.</param>
/// <param name="Members">Makes a distribution list, which has besides this only a display name and notes.</param>
/// <param name="DisplayName">Null is made from the name, the company or the first address.</param>
public sealed record ContactDraft(
    ContactName? Name = null,
    [DisplayText(255)] string? DisplayName = null,
    [ItemCount(50)] IReadOnlyList<ContactEmail>? Emails = null,
    [ItemCount(50)] IReadOnlyList<ContactPhone>? Phones = null,
    [StringLength(255)] string? Company = null,
    [StringLength(255)] string? Department = null,
    [StringLength(255)] string? JobTitle = null,
    [StringLength(16_000)] string? Notes = null,
    [ItemCount(20)] IReadOnlyList<ContactAddress>? Addresses = null,
    ContactBirthday? Birthday = null,
    [ItemCount(200)] IReadOnlyList<ContactMemberDraft>? Members = null,
    [ItemCount(64 * 1024)] byte[]? Photo = null,
    [ItemCount(20)] IReadOnlyList<ContactWebAddress>? WebAddresses = null);
