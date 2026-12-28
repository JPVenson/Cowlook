using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <summary>Conditions that must all hold. A null one does not count.</summary>
/// <param name="IsInBody">
/// Let the mail server look for <paramref name="Text"/> in the whole messages as well. This can take seconds, so ask without it first.
/// </param>
/// <param name="Text">Words that have to occur in subject, addresses or preview.</param>
public sealed record MessageFilter(
    [StringLength(512)] string? Text = null,
    [StringLength(256)] string? From = null,
    [StringLength(256)] string? To = null,
    [StringLength(256)] string? Subject = null,
    bool? IsUnread = null,
    bool? IsFlagged = null,
    bool? IsPinned = null,
    bool? HasAttachments = null,
    bool? IsToMe = null,
    bool? HasInvitation = null,
    bool? IsImportant = null,
    [StringLength(64)] string? Category = null,
    DateTimeOffset? After = null,
    DateTimeOffset? Before = null,
    long? MinSize = null,
    bool IsInBody = false);
