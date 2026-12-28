using Cowlook.Core.Mail;

namespace Cowlook.Core.Rendering;

/// <summary>What the header of a message says to people. The sender wrote it, and nobody has checked it.</summary>
public sealed record MessageLetterhead(RemoteAddress? From, IReadOnlyList<RemoteAddress> To, IReadOnlyList<RemoteAddress> Cc, string? Subject, DateTimeOffset? Date)
{
    public static MessageLetterhead Empty { get; } = new(null, [], [], null, null);
}
