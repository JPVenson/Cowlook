using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <param name="Kind">What is invited: a person, a room, or another thing. Rooms and things answer by themselves.</param>
public sealed record AttendeeDraft(
    [Required, StringLength(320, MinimumLength = 3)] string Address,
    [StringLength(255)] string? Name = null,
    [AllowedValues("required", "optional")] string Role = "required",
    [AllowedValues("individual", "room", "resource")] string Kind = "individual");
