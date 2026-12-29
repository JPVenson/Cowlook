namespace Cowlook.Contracts;

public sealed record ListSettingsPatch(
    string? Density = null,
    string? LeadingElement = null,
    int? PreviewLines = null,
    bool? SenderFirst = null,
    string? RowLayout = null,
    bool? Conversations = null,
    IReadOnlyList<MessageHighlight>? Highlights = null);
