using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <param name="UserName">At the other server, most often the address there.</param>
/// <param name="Password">mailcow keeps it, because it signs in there again and again.</param>
public sealed record MailFetchRequest(
    [Range(1, int.MaxValue)] int SourceId,
    [Required, StringLength(255, MinimumLength = 1)] string UserName,
    [Required, StringLength(255, MinimumLength = 1)] string Password,
    [AllowedValues(20, 60, 1440)] int IntervalMinutes = 60,
    [Range(1, 32000)] int? MaxAgeDays = null,
    [StringLength(60), RegularExpression(@"^[\p{L}\p{N}][\p{L}\p{N} _\-]*$")] string? Folder = null)
{
    /// <summary>Not the password, which would end in a log otherwise.</summary>
    public override string ToString() => $"{SourceId} {UserName}";
}
