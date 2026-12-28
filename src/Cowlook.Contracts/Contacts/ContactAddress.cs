using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <summary>A postal address. At least one part is needed.</summary>
/// <param name="Street">Street and number, possibly several lines.</param>
/// <param name="Region">State or province.</param>
/// <param name="PostOfficeBox">Rarely used. Send it back as it came.</param>
/// <param name="Extension">Flat or floor, rarely used. Send it back as it came.</param>
/// <param name="Use"><c>home</c>, <c>work</c> or <c>other</c>.</param>
/// <param name="Label">A name of its own instead of <paramref name="Use"/>, as some phones write it.</param>
public sealed record ContactAddress(
    [StringLength(500)] string? Street = null,
    [StringLength(50)] string? PostalCode = null,
    [StringLength(200)] string? City = null,
    [StringLength(200)] string? Region = null,
    [StringLength(200)] string? Country = null,
    [StringLength(100)] string? PostOfficeBox = null,
    [StringLength(200)] string? Extension = null,
    [AllowedValues("home", "work", "other")] string Use = "other",
    bool IsPreferred = false,
    [StringLength(100)] string? Label = null);
