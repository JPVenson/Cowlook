namespace Cowlook.Contracts;

/// <param name="UndoSeconds">How long a message waits after Send, so that it can still be stopped.</param>
/// <param name="RemindOfAttachments">Ask before sending a text that speaks of an attachment and has none.</param>
/// <param name="SignByDefault">New messages and answers are signed unless the person turns it off.</param>
/// <param name="HidesSubject">The subject of an encrypted message is encrypted as well, and everybody else sees <c>[...]</c>.</param>
/// <param name="Signatures">Of whole accounts. One that is gone counts as none.</param>
/// <param name="Font">Of new messages and answers: <c>sans</c>, <c>serif</c>, <c>mono</c>, or an empty text for what the recipient's program uses.</param>
/// <param name="FontSize">In points, or 0 for what the recipient's program uses.</param>
/// <param name="DefaultReply">The answer that stands first and has the key R: <c>reply</c> or <c>replyAll</c>.</param>
/// <param name="DefaultFormat"><c>html</c> or <c>plainText</c>, for new messages and answers.</param>
public sealed record ComposeSettings(int UndoSeconds, bool AlwaysShowBcc, bool RemindOfAttachments, string DefaultFormat = "html", bool SignByDefault = false, bool HidesSubject = true,
    IReadOnlyList<AccountSignatures>? Signatures = null, string Font = "", int FontSize = 0, string DefaultReply = "reply");
