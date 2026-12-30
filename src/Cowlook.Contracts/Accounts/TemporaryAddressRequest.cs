using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <summary>Makes a temporary address, or gives one another end.</summary>
/// <param name="Days">From now on. Null for as long as somebody wants.</param>
/// <param name="Description">What it is for. Only for a new one.</param>
public sealed record TemporaryAddressRequest([Range(1, 3650)] int? Days, [DisplayText(200)] string? Description = null);
