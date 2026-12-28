using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <param name="Kind"><c>voice</c>, <c>mobile</c>, <c>fax</c> or <c>pager</c>.</param>
/// <param name="Use"><c>home</c>, <c>work</c> or <c>other</c>.</param>
/// <param name="Label">A name of its own instead of <paramref name="Use"/>, as some phones write it.</param>
public sealed record ContactPhone(
    [Required, StringLength(100, MinimumLength = 1)] string Number,
    [AllowedValues("voice", "mobile", "fax", "pager")] string Kind = "voice",
    [AllowedValues("home", "work", "other")] string Use = "other",
    bool IsPreferred = false,
    [StringLength(100)] string? Label = null);
