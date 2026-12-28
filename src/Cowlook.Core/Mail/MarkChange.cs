namespace Cowlook.Core.Mail;

/// <summary>Marks to set and to take away. Marks of other programs stay as they are.</summary>
/// <param name="Added">Further keywords to set, in lower case.</param>
/// <param name="Removed">Keywords to take away.</param>
public sealed record MarkChange(
    bool? IsSeen = null, bool? IsFlagged = null, bool? IsAnswered = null, bool? IsForwarded = null, bool? IsPinned = null,
    IReadOnlyList<string>? Added = null, IReadOnlyList<string>? Removed = null);
