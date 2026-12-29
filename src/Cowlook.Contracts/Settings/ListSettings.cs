namespace Cowlook.Contracts;

public sealed record ListSettings(
    string Density, string LeadingElement, int PreviewLines, bool SenderFirst, string RowLayout, bool Conversations = true,
    IReadOnlyList<MessageHighlight>? Highlights = null);
