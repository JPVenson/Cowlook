namespace Cowlook.Contracts;

/// <summary>What a list shows of a message.</summary>
/// <param name="Kind">One of <c>mail</c>, <c>invitation</c>, <c>cancellation</c>, <c>response</c>, <c>other</c>.</param>
/// <param name="To">The first three recipients. <paramref name="ToCount"/> tells how many there are.</param>
/// <param name="Preview">Null until it has been fetched. A change event tells when it is there.</param>
/// <param name="Importance">One of <c>low</c>, <c>normal</c>, <c>high</c>.</param>
/// <param name="Files">The names of the first attachments. Null if there are none or nobody has told them.</param>
/// <param name="Categories">Keywords other programs and cowlook have set, in lower case.</param>
public sealed record MessageSummary(
    Guid Id,
    Guid AccountId,
    Guid FolderId,
    Guid ThreadId,
    string Kind,
    string? Subject,
    MailAddress? From,
    IReadOnlyList<MailAddress> To,
    int ToCount,
    DateTimeOffset ReceivedAt,
    DateTimeOffset? SentAt,
    long Size,
    string? Preview,
    bool IsUnread,
    bool IsFlagged,
    bool IsPinned,
    bool IsAnswered,
    bool IsForwarded,
    bool IsDraft,
    string Importance,
    bool HasAttachments,
    bool HasInvitation,
    IReadOnlyList<string> Categories,
    IReadOnlyList<string>? Files = null);
