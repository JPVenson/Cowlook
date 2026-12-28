using Cowlook.Core.Mail;

namespace Cowlook.Core.Repositories;

public sealed record MessageDetailDto(
    MessageDto Message,
    IReadOnlyList<RemoteAddress> To,
    IReadOnlyList<RemoteAddress> Cc,
    IReadOnlyList<RemoteAddress> Bcc,
    IReadOnlyList<RemoteAddress> ReplyTo,
    RemoteAddress? Sender,
    string? InternetMessageId,
    IReadOnlyList<string> References,
    string? DraftKey);
