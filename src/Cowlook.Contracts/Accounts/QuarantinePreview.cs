namespace Cowlook.Contracts;

/// <summary>What a message says that was held back. It is shown as text, without pictures, and nothing of it can be opened or saved.</summary>
/// <param name="Html">For the frame of a message. Null if the message is too large to be shown.</param>
/// <param name="Files">Names of the attachments.</param>
public sealed record QuarantinePreview(MailAddress? From, IReadOnlyList<MailAddress> To, string? Subject, DateTimeOffset? SentAt, string? Html, IReadOnlyList<string> Files);
