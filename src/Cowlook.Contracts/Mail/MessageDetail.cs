namespace Cowlook.Contracts;

/// <summary>A message with everything but its body.</summary>
/// <param name="Sender">Who has really sent it, if that is somebody else than the author.</param>
/// <param name="References">Ids of the messages before this one in the conversation, as it names them itself: the first one, and the latest ones.</param>
/// <param name="DraftId">The draft of cowlook this message is the copy of, or null.</param>
public sealed record MessageDetail(
    MessageSummary Summary,
    IReadOnlyList<MailAddress> To,
    IReadOnlyList<MailAddress> Cc,
    IReadOnlyList<MailAddress> Bcc,
    IReadOnlyList<MailAddress> ReplyTo,
    MailAddress? Sender,
    string? InternetMessageId,
    IReadOnlyList<string> References,
    Guid? DraftId = null);
