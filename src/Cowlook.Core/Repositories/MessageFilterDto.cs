using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Repositories;

/// <summary>Conditions that must all hold. A null one does not count.</summary>
/// <param name="Words">Folded words that have to occur in subject, addresses or preview.</param>
/// <param name="Hits">What the mail server has found. It counts as if the words were there.</param>
public sealed record MessageFilterDto(
    IReadOnlyList<string>? Words = null,
    string? From = null,
    string? To = null,
    string? Subject = null,
    bool? IsUnread = null,
    bool? IsFlagged = null,
    bool? IsPinned = null,
    bool? HasAttachments = null,
    bool? IsToMe = null,
    bool? HasInvitation = null,
    bool? IsImportant = null,
    string? Keyword = null,
    DateTimeOffset? After = null,
    DateTimeOffset? Before = null,
    long? MinSize = null,
    IReadOnlyCollection<MessageId>? Hits = null,
    string? FileName = null);
