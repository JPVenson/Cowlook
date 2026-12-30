namespace Cowlook.Contracts;

/// <summary>A message somebody is writing.</summary>
/// <param name="Mode">One of <c>new</c>, <c>reply</c>, <c>replyAll</c>, <c>forward</c>, <c>edit</c>.</param>
/// <param name="Html">For the editor. Already sanitised.</param>
/// <param name="Importance">One of <c>low</c>, <c>normal</c>, <c>high</c>.</param>
/// <param name="LockedBy">The send operation that has it, or null.</param>
/// <param name="AddressToCheck">
/// The original was delivered to this address. If the mailbox may send from it, it is the right sender for the answer (D-106).
/// </param>
/// <param name="HasProposal">It suggests another time for a meeting, which the organiser can take over.</param>
/// <param name="RequestsReceipt">The recipients are asked to say when they have opened it.</param>
/// <param name="Signs">As in <see cref="DraftContent"/>.</param>
/// <param name="Encrypts">As in <see cref="DraftContent"/>. On for the answer to a message that came encrypted.</param>
/// <param name="IsOnlyHere">The mailbox has had no copy of this version for some minutes, so other devices do not see it.</param>
/// <param name="IsPlainText">The message leaves as text only. <paramref name="Html"/> has one block for each line then.</param>
/// <param name="ReplyTo">As in <see cref="DraftContent"/>.</param>
public sealed record Draft(
    Guid Id,
    Guid AccountId,
    string Etag,
    string Mode,
    Guid? SourceMessageId,
    MailAddress From,
    IReadOnlyList<MailAddress> To,
    IReadOnlyList<MailAddress> Cc,
    IReadOnlyList<MailAddress> Bcc,
    string Subject,
    string Html,
    string Importance,
    IReadOnlyList<DraftAttachment> Attachments,
    DateTimeOffset SavedAt,
    Guid? LockedBy = null,
    string? AddressToCheck = null,
    bool IsPlainText = false,
    bool IsOnlyHere = false,
    bool HasProposal = false,
    bool RequestsReceipt = false,
    bool Signs = false,
    bool Encrypts = false,
    IReadOnlyList<MailAddress>? ReplyTo = null)
{
    /// <summary>Everything the person can change, for saving it with a change. Written once, so that no part of it is lost on the way.</summary>
    public DraftContent ToContent() => new(From, To, Cc, Bcc, Subject, Html, Importance, IsPlainText, RequestsReceipt, Signs, Encrypts, AccountId, ReplyTo);
}
