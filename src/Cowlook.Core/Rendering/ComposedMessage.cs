namespace Cowlook.Core.Rendering;

/// <param name="Size">Bytes written.</param>
/// <param name="Sha256">Of the bytes written, in lower-case hexadecimal.</param>
/// <param name="Recipients">The distinct addresses of To, Cc and Bcc for the envelope, with the host as A-label.</param>
/// <param name="BccHeader">
/// The complete Bcc field including its line end, or null without such recipients. It was not written. The copy in the Sent
/// folder is this field followed by the message, and nothing else may ever carry it.
/// </param>
public sealed record ComposedMessage(long Size, string Sha256, IReadOnlyList<string> Recipients, string? BccHeader);
