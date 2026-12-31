using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <summary>Everything the person can change, as a whole.</summary>
/// <param name="RequestsReceipt">Asks the recipients to say when they have opened the message. Many programs ignore it, and people can decline.</param>
/// <param name="Signs">The message is signed when it is sent, which needs an own key that is unlocked.</param>
/// <param name="Encrypts">Only the recipients and the sender can read it. The subject stays readable.</param>
/// <param name="IsPlainText">The message leaves as text only. Whatever formatting is in <paramref name="Html"/> is taken out.</param>
/// <param name="AccountId">The account <paramref name="From"/> belongs to. The draft moves there if it is another one than before. Null leaves it where it is.</param>
/// <param name="ReplyTo">Where answers to this message go. Null or an empty list for what belongs to the sender.</param>
public sealed record DraftContent(
    [Required] MailAddress From,
    [Required, MaxItems(500)] IReadOnlyList<MailAddress> To,
    [Required, MaxItems(500)] IReadOnlyList<MailAddress> Cc,
    [Required, MaxItems(500)] IReadOnlyList<MailAddress> Bcc,
    [Required(AllowEmptyStrings = true), StringLength(998)] string Subject,
    [Required(AllowEmptyStrings = true), StringLength(DraftContent.MaxHtmlLength)] string Html,
    [AllowedValues("low", "normal", "high")] string Importance = "normal",
    bool IsPlainText = false,
    bool RequestsReceipt = false,
    bool Signs = false,
    bool Encrypts = false,
    Guid? AccountId = null,
    [MaxItems(10)] IReadOnlyList<MailAddress>? ReplyTo = null)
{
    public const int MaxHtmlLength = 2 * 1024 * 1024;
}
