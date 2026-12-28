namespace Cowlook.Core.Repositories;

/// <summary>Conditions that must all hold. A null one does not count.</summary>
/// <param name="Words">Folded words that have to occur in subject, addresses or preview.</param>
/// <param name="Uids">Hits of the server's own search, which count like the words.</param>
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
    long? MinSize = null);
