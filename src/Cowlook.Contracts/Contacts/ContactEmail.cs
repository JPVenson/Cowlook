using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <param name="Use"><c>home</c>, <c>work</c> or <c>other</c>.</param>
/// <param name="Label">A name of its own instead of <paramref name="Use"/>, as some phones write it.</param>
public sealed record ContactEmail(
    [Required, StringLength(320, MinimumLength = 3)] string Address,
    [AllowedValues("home", "work", "other")] string Use = "other",
    bool IsPreferred = false,
    [StringLength(100)] string? Label = null);
