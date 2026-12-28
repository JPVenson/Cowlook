namespace Cowlook.Contracts;

/// <summary>An opened message.</summary>
/// <param name="Html">A complete document for the frame. Never put it anywhere else.</param>
/// <param name="Text">The same as plain text.</param>
/// <param name="Attachments">What is left beside the text. Pictures the text shows are marked as inline.</param>
public sealed record MessageBody(MessageDetail Message, BodyInfo Info, string Html, string Text, IReadOnlyList<AttachmentSummary> Attachments);
