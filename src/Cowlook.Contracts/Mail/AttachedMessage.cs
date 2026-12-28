namespace Cowlook.Contracts;

/// <summary>A message that is attached to another one. Nobody has checked what its header says.</summary>
/// <param name="Html">For the same frame as that of a message.</param>
/// <param name="Attachments">Their ids are places in the outer message, so they are downloaded like its own ones.</param>
public sealed record AttachedMessage(
    MailAddress? From, IReadOnlyList<MailAddress> To, IReadOnlyList<MailAddress> Cc, string? Subject, DateTimeOffset? SentAt, BodyInfo Info, string Html,
    IReadOnlyList<AttachmentSummary> Attachments);
