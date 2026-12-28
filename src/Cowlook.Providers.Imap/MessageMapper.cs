using Cowlook.Core.Mail;
using MailKit;
using MimeKit;

namespace Cowlook.Providers.Imap;

/// <summary>Turns what MailKit reports into cowlook's own records.</summary>
internal static class MessageMapper
{
    public const string ForwardedKeyword = "$Forwarded";
    public const string DraftHeader = "X-Cowlook-Draft";

    private const int MaxTextLength = 1000;
    private const int MaxReferences = 50;

    public static RemoteMessage ToMessage(IMessageSummary summary)
    {
        var envelope = summary.Envelope ?? new Envelope();
        var (hasAttachments, method) = Inspect(summary.Body);
        return new(
            summary.UniqueId.Id,
            ToMarks(summary.Flags ?? MessageFlags.None, summary.Keywords),
            (summary.InternalDate ?? envelope.Date ?? DateTimeOffset.UnixEpoch).ToUniversalTime(),
            envelope.Date?.ToUniversalTime(),
            summary.Size ?? 0,
            Clean(envelope.Subject),
            ToAddresses(envelope.From).FirstOrDefault(),
            ToAddresses(envelope.Sender).FirstOrDefault(),
            ToAddresses(envelope.To),
            ToAddresses(envelope.Cc),
            ToAddresses(envelope.Bcc),
            ToAddresses(envelope.ReplyTo),
            Clean(envelope.MessageId),
            Clean(envelope.InReplyTo),
            [.. (summary.References ?? []).TakeLast(MaxReferences)],
            hasAttachments,
            method,
            ToImportance(summary.Headers),
            ToPreview(summary.PreviewText),
            summary.Headers?[DraftHeader]);
    }

    public static MessageMarks ToMarks(MessageFlags flags, IEnumerable<string>? keywords)
    {
        var names = keywords is null ? [] : keywords.Select(name => name.ToLowerInvariant()).Distinct().Order(StringComparer.Ordinal).ToArray();
        return new(flags.HasFlag(MessageFlags.Seen), flags.HasFlag(MessageFlags.Flagged), flags.HasFlag(MessageFlags.Answered),
            names.Contains("$forwarded"), flags.HasFlag(MessageFlags.Draft), flags.HasFlag(MessageFlags.Deleted), names);
    }

    /// <returns>At most 255 characters, empty for a message without text, null if nobody asked.</returns>
    public static string? ToPreview(string? text) => text is null ? null : Clean(text) is { } cleaned ? cleaned[..Math.Min(cleaned.Length, 255)] : "";

    /// <summary>
    /// Text for a list: no control characters and no marks that change the direction of what follows, so that a subject cannot
    /// disguise what stands next to it.
    /// </summary>
    public static string? Clean(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        var result = new System.Text.StringBuilder(Math.Min(text.Length, MaxTextLength));
        var isSpace = true;
        foreach (var sign in text)
        {
            if (sign is '\u200E' or '\u200F' or (>= '\u202A' and <= '\u202E') or (>= '\u2066' and <= '\u2069') or '\uFEFF')
            {
                continue;
            }

            var isNextSpace = char.IsControl(sign) || char.IsWhiteSpace(sign);
            if (!isNextSpace)
            {
                result.Append(sign);
            }
            else if (!isSpace)
            {
                result.Append(' ');
            }

            isSpace = isNextSpace;
            if (result.Length >= MaxTextLength)
            {
                break;
            }
        }

        return result.ToString().TrimEnd() is { Length: > 0 } cleaned ? cleaned : null;
    }

    private static RemoteAddress[] ToAddresses(InternetAddressList? list) =>
        [.. (list?.Mailboxes ?? []).Where(mailbox => !string.IsNullOrEmpty(mailbox.Address))
            .Select(mailbox => new RemoteAddress(Clean(mailbox.Name), Clean(mailbox.Address)!))];

    private static int ToImportance(HeaderList? headers)
    {
        if (headers?[HeaderId.Importance]?.Trim() is { Length: > 0 } importance)
        {
            return importance.Equals("high", StringComparison.OrdinalIgnoreCase) ? 1
                : importance.Equals("low", StringComparison.OrdinalIgnoreCase) ? -1 : 0;
        }

        return headers?[HeaderId.XPriority]?.TrimStart() is [var level, ..] ? level switch { '1' or '2' => 1, '4' or '5' => -1, _ => 0 } : 0;
    }

    /// <summary>
    /// Finds attachments and an invitation in the structure. Pictures a related group carries for its HTML do not count.
    /// </summary>
    private static (bool HasAttachments, string? Method) Inspect(BodyPart? part, bool isRelated = false)
    {
        switch (part)
        {
            case BodyPartMultipart multipart:
                var related = multipart.ContentType.IsMimeType("multipart", "related");
                var parts = multipart.BodyParts.Select(child => Inspect(child, related)).ToArray();
                return (parts.Any(child => child.HasAttachments), parts.Select(child => child.Method).FirstOrDefault(method => method is not null));
            case BodyPartMessage:
                return (true, null);
            case BodyPartBasic basic:
                var method = basic.ContentType.IsMimeType("text", "calendar") ? basic.ContentType.Parameters["method"]?.Trim().ToUpperInvariant() : null;
                var isShownInText = isRelated && basic.ContentId is { Length: > 0 } && !basic.IsAttachment;
                var isBody = basic.ContentType.IsMimeType("text", "plain") || basic.ContentType.IsMimeType("text", "html");
                var isSignature = basic.ContentType.IsMimeType("application", "pgp-signature") || basic.ContentType.IsMimeType("application", "pkcs7-signature")
                    || basic.ContentType.IsMimeType("application", "x-pkcs7-signature");
                return (basic.IsAttachment || (!isShownInText && !isSignature && method is null && (!isBody || basic.FileName is { Length: > 0 })), method);
            default:
                return (false, null);
        }
    }
}
