using Cowlook.Contracts;

namespace Cowlook.Client.Components.Mail;

/// <param name="Kind">One of <c>new</c>, <c>reply</c>, <c>replyAll</c>, <c>forward</c>.</param>
/// <param name="Original">The message that is answered or forwarded, or null.</param>
public sealed record ComposeRequest(string Kind, MessageSummary? Original = null);
