namespace Cowlook.Core.Sogo;

/// <summary>An out-of-office message.</summary>
/// <param name="IsOn">SOGo keeps the text of one that is switched off.</param>
/// <param name="Start">The first day, or null.</param>
/// <param name="End">The last day, or null.</param>
/// <param name="HasHours">It is for some hours or days of the week only.</param>
/// <param name="DiscardsMail">What comes meanwhile is thrown away.</param>
public sealed record SogoReply(bool IsOn, string Text, string? Subject, int Days, DateOnly? Start, DateOnly? End, bool HasHours, bool DiscardsMail);
