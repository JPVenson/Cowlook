namespace Cowlook.Core.Mail;

/// <summary>Marks to set and to take away. Marks of other programs stay as they are.</summary>
public sealed record MarkChange(
    bool? IsSeen = null, bool? IsFlagged = null, bool? IsAnswered = null, bool? IsForwarded = null, bool? IsPinned = null);
