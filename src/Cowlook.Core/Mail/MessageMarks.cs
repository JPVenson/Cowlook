namespace Cowlook.Core.Mail;

/// <summary>Everything about a message that can change after it has arrived.</summary>
/// <param name="Keywords">Further keywords of this or other programs, in lower case.</param>
public sealed record MessageMarks(
    bool IsSeen, bool IsFlagged, bool IsAnswered, bool IsForwarded, bool IsDraft, bool IsDeleted, IReadOnlyList<string> Keywords)
{
    /// <summary>cowlook's own keyword for a message that stays at the top.</summary>
    public const string PinKeyword = "$pinned";

    public bool IsPinned => Keywords.Contains(PinKeyword);
}
