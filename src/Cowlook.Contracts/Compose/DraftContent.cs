using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <summary>Everything the person can change, as a whole.</summary>
/// <param name="IsPlainText">The message leaves as text only. Whatever formatting is in <paramref name="Html"/> is taken out.</param>
public sealed record DraftContent(
    [Required] MailAddress From,
    [Required, MaxItems(500)] IReadOnlyList<MailAddress> To,
    [Required, MaxItems(500)] IReadOnlyList<MailAddress> Cc,
    [Required, MaxItems(500)] IReadOnlyList<MailAddress> Bcc,
    [Required(AllowEmptyStrings = true), StringLength(998)] string Subject,
    [Required(AllowEmptyStrings = true), StringLength(2 * 1024 * 1024)] string Html,
    [AllowedValues("low", "normal", "high")] string Importance = "normal",
    bool IsPlainText = false);
