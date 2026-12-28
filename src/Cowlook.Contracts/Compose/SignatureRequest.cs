using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <param name="Id">Null for a new one.</param>
public sealed record SignatureRequest(
    Guid? Id, [NotEmptyId] Guid AccountId, [Required, StringLength(100)] string Name, [Required(AllowEmptyStrings = true), StringLength(100_000)] string Html, bool IsTemplate = false);
