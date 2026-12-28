namespace Cowlook.Core.Rendering;

/// <summary>Says that a message was shown to the person it was sent to (RFC 8098). It never quotes the message.</summary>
/// <param name="Text">For people. Programs read the part behind it.</param>
/// <param name="OriginalMessageId">A malformed one is left out, because its sender chose it.</param>
/// <param name="IsAutomatic">Nobody was asked before it left.</param>
public sealed record OutgoingReceipt(
    OutgoingAddress From, OutgoingAddress To, string Subject, string MessageId, DateTimeOffset Date, string Text, string? OriginalMessageId, bool IsAutomatic);
