using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

public sealed record AttendeeDraft(
    [Required, StringLength(320, MinimumLength = 3)] string Address,
    [StringLength(255)] string? Name = null,
    [AllowedValues("required", "optional")] string Role = "required");
