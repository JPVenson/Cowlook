namespace Cowlook.Contracts;

/// <param name="UndoSeconds">How long a message waits after Send, so that it can still be stopped.</param>
/// <param name="RemindOfAttachments">Ask before sending a text that speaks of an attachment and has none.</param>
/// <param name="DefaultFormat"><c>html</c> or <c>plainText</c>, for new messages and answers.</param>
public sealed record ComposeSettings(int UndoSeconds, bool AlwaysShowBcc, bool RemindOfAttachments, string DefaultFormat = "html");
