using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <summary>Somebody who belongs into a distribution list. Whoever is not in the address book of the list yet is added to it.</summary>
public sealed record ContactMemberDraft([DisplayText(255)] string? Name, [Required, StringLength(320)] string Address);
