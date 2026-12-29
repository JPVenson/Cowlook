using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <summary>Finds the colour of a message in the list.</summary>
public static class Highlights
{
    /// <param name="ownAddress">Of the mailbox the message is in.</param>
    /// <returns>The colour of the first one that fits, or null.</returns>
    public static string? ColorOf(IReadOnlyList<MessageHighlight> highlights, MessageSummary message, string? ownAddress) =>
        highlights.FirstOrDefault(highlight => Fits(highlight, message, ownAddress))?.Color;

    private static bool Fits(MessageHighlight highlight, MessageSummary message, string? ownAddress) =>
        (highlight.From is not { } from || Contains(message.From?.Address, from) || Contains(message.From?.Name, from))
        && (highlight.Subject is not { } subject || Contains(message.Subject, subject))
        && (!highlight.IsOnlyToMe || (message is { ToCount: 1, To: [var only, ..] } && only.Address.Equals(ownAddress, StringComparison.OrdinalIgnoreCase)))
        && (!highlight.IsImportant || message.Importance == "high");

    private static bool Contains(string? text, string part) => text?.Contains(part, StringComparison.OrdinalIgnoreCase) == true;
}
