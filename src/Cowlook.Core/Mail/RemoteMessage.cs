namespace Cowlook.Core.Mail;

/// <summary>What a list needs to know about a message. Its body is never read for this.</summary>
/// <param name="InvitationMethod">Method of a calendar part in upper case, or null.</param>
/// <param name="Importance">-1 low, 0 normal, 1 high.</param>
/// <param name="Preview">Null if it was not asked for.</param>
/// <param name="DraftKey">Content of <c>X-Cowlook-Draft</c>, or null.</param>
/// <param name="Files">The names of the first attachments, as far as they have one.</param>
/// <param name="IsNewsletter">It has the header <c>List-Unsubscribe</c>.</param>
public sealed record RemoteMessage(
    long Uid,
    MessageMarks Marks,
    DateTimeOffset ReceivedAt,
    DateTimeOffset? SentAt,
    long Size,
    string? Subject,
    RemoteAddress? From,
    RemoteAddress? Sender,
    IReadOnlyList<RemoteAddress> To,
    IReadOnlyList<RemoteAddress> Cc,
    IReadOnlyList<RemoteAddress> Bcc,
    IReadOnlyList<RemoteAddress> ReplyTo,
    string? MessageId,
    string? InReplyTo,
    IReadOnlyList<string> References,
    bool HasAttachments,
    string? InvitationMethod,
    int Importance,
    string? Preview,
    string? DraftKey,
    bool IsNewsletter = false,
    IReadOnlyList<string>? Files = null);
