using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <summary>The parts of a name.</summary>
/// <param name="Given">First name.</param>
/// <param name="Family">Last name.</param>
/// <param name="Additional">Middle names.</param>
/// <param name="Prefix">Such as "Dr.".</param>
/// <param name="Suffix">Such as "Jr.".</param>
public sealed record ContactName(
    [StringLength(100)] string? Given = null,
    [StringLength(100)] string? Family = null,
    [StringLength(100)] string? Additional = null,
    [StringLength(50)] string? Prefix = null,
    [StringLength(50)] string? Suffix = null);
