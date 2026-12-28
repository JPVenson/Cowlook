namespace Cowlook.Contracts;

/// <summary>A text file as text. Text of strangers: never show it as anything but text.</summary>
/// <param name="IsTruncated">Only the beginning, because the file is large.</param>
public sealed record AttachmentText(string Text, bool IsTruncated);
