using Cowlook.Core.Identifiers;
using Cowlook.Core.Mail;

namespace Cowlook.Core.Repositories;

/// <summary>A message somebody is writing.</summary>
/// <param name="Mode">One of <c>new</c>, <c>reply</c>, <c>replyAll</c>, <c>forward</c>, <c>edit</c>.</param>
/// <param name="SourceId">The message it answers or forwards.</param>
/// <param name="Html">Already sanitised. Pictures are references to attachments.</param>
/// <param name="Revision">Goes up with every change of the content.</param>
/// <param name="LockedBy">The send operation that has it at the moment, or null.</param>
/// <param name="Copy">The copy in the mailbox's Drafts folder, or null.</param>
/// <param name="IsPlainText">It leaves as text only.</param>
/// <param name="Proposal">The calendar part in which another time is suggested, or null.</param>
/// <param name="RequestsReceipt">The sender wants to know when it is opened.</param>
/// <param name="Signs">It is signed when it is sent.</param>
/// <param name="Encrypts">It is encrypted when it is sent, and its text is protected in the store until then.</param>
public sealed record DraftDto(
    Guid Id,
    AccountId AccountId,
    string Mode,
    MessageId? SourceId,
    string? InReplyTo,
    IReadOnlyList<string> References,
    RemoteAddress From,
    IReadOnlyList<RemoteAddress> To,
    IReadOnlyList<RemoteAddress> Cc,
    IReadOnlyList<RemoteAddress> Bcc,
    string Subject,
    string Html,
    int Importance,
    int Revision,
    Guid? LockedBy,
    DraftCopyDto? Copy,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    IReadOnlyList<DraftAttachmentDto> Attachments,
    bool IsPlainText = false,
    string? Proposal = null,
    bool RequestsReceipt = false,
    bool Signs = false,
    bool Encrypts = false)
{
    /// <summary>Where answers go, if the person has chosen that for this message.</summary>
    public IReadOnlyList<RemoteAddress> ReplyTo { get; init; } = [];
}
