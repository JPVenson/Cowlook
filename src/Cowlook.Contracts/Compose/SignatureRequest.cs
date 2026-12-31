using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <param name="Id">Null for a new one.</param>
public sealed record SignatureRequest(
    Guid? Id, [NotEmptyId] Guid AccountId, [Required, StringLength(100)] string Name, [Required(AllowEmptyStrings = true), StringLength(100_000)] string Html, bool IsTemplate = false)
{
    /// <summary>For one picture. It leaves with every message.</summary>
    public const int MaxPictureBytes = 512 * 1024;
}
