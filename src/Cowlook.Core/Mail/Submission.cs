namespace Cowlook.Core.Mail;

/// <param name="Message">The finished message, with its lines ending in CR LF.</param>
public sealed record Submission(string From, IReadOnlyList<string> Recipients, Stream Message, long Size);
