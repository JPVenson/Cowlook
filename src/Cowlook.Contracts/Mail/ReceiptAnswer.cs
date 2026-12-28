using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <summary>The answer to a <see cref="ReceiptRequest"/>. There is only one, whatever it is.</summary>
/// <param name="Send">False keeps the message from asking again, in every program.</param>
/// <param name="IsAutomatic">Nobody was asked. Refused if the receipt would go to somebody else than the sender.</param>
/// <param name="Language">Of its text, for example <c>de</c>.</param>
public sealed record ReceiptAnswer(bool Send, bool IsAutomatic = false, [StringLength(10)] string? Language = null);
