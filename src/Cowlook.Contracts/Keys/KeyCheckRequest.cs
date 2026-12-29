using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <summary>Asks whether a message can be signed and encrypted.</summary>
/// <param name="From">The address of the sender.</param>
/// <param name="Recipients">Addresses of everybody it goes to.</param>
public sealed record KeyCheckRequest([Required, StringLength(320)] string From, [Required, MaxItems(500)] IReadOnlyList<string> Recipients);
