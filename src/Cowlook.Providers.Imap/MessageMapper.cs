using Cowlook.Core.Mail;
using MailKit;
using MimeKit;

namespace Cowlook.Providers.Imap;

/// <summary>Turns what MailKit reports into cowlook's own records.</summary>
internal static class MessageMapper
{
    public const string ForwardedKeyword = "$Forwarded";
    public const string DraftHeader = "X-Cowlook-Draft";
    public const string LeaveHeader = "List-Unsubscribe";

    private const int MaxTextLength = 1000;
    private const int MaxPreviewLength = 255;
    private const int MaxReferences = 50;
    private const int MaxMethodLength = 32;
    private const int MaxFiles = 10;
    private const int MaxFileNameLength = 200;
    private static readonly string[] Protections = ["mime", "signature"];

    public static RemoteMessage ToMessage(IMessageSummary summary)
    {
        var envelope = summary.Envelope ?? new Envelope();
        var files = new List<string>();
        var (hasAttachments, method) = Inspect(summary.Body, files);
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
            [.. (summary.References ?? []).TakeLast(MaxReferences).Select(Clean).OfType<string>()],
            hasAttachments,
            method,
            ToImportance(summary.Headers),
            ToPreview(summary.PreviewText),
            Clean(summary.Headers?[DraftHeader]),
            summary.Headers?[LeaveHeader] is { Length: > 0 },
            files);
    }

    public static MessageMarks ToMarks(MessageFlags flags, IEnumerable<string>? keywords)
    {
        var names = keywords is null ? [] : keywords.Select(name => name.ToLowerInvariant()).Distinct().Order(StringComparer.Ordinal).ToArray();
        return new(flags.HasFlag(MessageFlags.Seen), flags.HasFlag(MessageFlags.Flagged), flags.HasFlag(MessageFlags.Answered),
            names.Contains("$forwarded"), flags.HasFlag(MessageFlags.Draft), flags.HasFlag(MessageFlags.Deleted), names);
    }

    /// <returns>At most 255 characters, empty for a message without text, null if nobody asked.</returns>
    public static string? ToPreview(string? text) => text is null ? null : Shorten(text, MaxPreviewLength) ?? "";

    /// <summary>
    /// Text for a list: no control characters and no marks that change the direction of what follows, so that a subject cannot
    /// disguise what stands next to it. Half of a pair of surrogates would be refused by the database, and with it the whole folder,
    /// so there is none in the result, neither from the sender nor from cutting.
    /// </summary>
    public static string? Clean(string? text) => Shorten(text, MaxTextLength);

    private static string? Shorten(string? text, int maxLength)
    {
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        var result = new System.Text.StringBuilder(Math.Min(text.Length, maxLength));
        var isSpace = true;
        foreach (var sign in text.EnumerateRunes())
        {
            if (sign.Value is 0x200E or 0x200F or (>= 0x202A and <= 0x202E) or (>= 0x2066 and <= 0x2069) or 0xFEFF
                || (sign.Value & 0xFFFE) == 0xFFFE) // No characters at all, and the normalisation of a text fails on them.
            {
                continue;
            }

            if (result.Length + sign.Utf16SequenceLength > maxLength)
            {
                break;
            }

            var isNextSpace = System.Text.Rune.IsControl(sign) || System.Text.Rune.IsWhiteSpace(sign);
            if (!isNextSpace)
            {
                result.Append(sign);
            }
            else if (!isSpace)
            {
                result.Append(' ');
            }

            isSpace = isNextSpace;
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
    /// Finds attachments and an invitation in the structure. Pictures a related group carries for its HTML do not count, and neither do signatures.
    /// Whether there is a file in an encrypted message cannot be seen from outside.
    /// </summary>
    /// <param name="files">Gets the names of the attachments.</param>
    private static (bool HasAttachments, string? Method) Inspect(BodyPart? part, List<string> files, bool isRelated = false)
    {
        switch (part)
        {
            case BodyPartMultipart encrypted when encrypted.ContentType.IsMimeType("multipart", "encrypted"):
                return (false, null);
            case BodyPartMultipart multipart:
                var related = multipart.ContentType.IsMimeType("multipart", "related");
                var parts = multipart.BodyParts.Select(child => Inspect(child, files, related)).ToArray();
                return (parts.Any(child => child.HasAttachments), parts.Select(child => child.Method).FirstOrDefault(method => method is not null));
            case BodyPartMessage:
                return (true, null);
            case BodyPartBasic basic:
                var method = basic.ContentType.IsMimeType("text", "calendar") ? Shorten(basic.ContentType.Parameters["method"], MaxMethodLength)?.ToUpperInvariant() : null;
                var isShownInText = isRelated && basic.ContentId is { Length: > 0 } && !basic.IsAttachment;
                var isBody = basic.ContentType.IsMimeType("text", "plain") || basic.ContentType.IsMimeType("text", "html");
                var isProtection = basic.ContentType.IsMimeType("application", "pgp-signature")
                    || Protections.Any(type => basic.ContentType.IsMimeType("application", $"pkcs7-{type}") || basic.ContentType.IsMimeType("application", $"x-pkcs7-{type}"));
                var isFile = !isProtection && (basic.IsAttachment || (!isShownInText && method is null && (!isBody || basic.FileName is { Length: > 0 })));
                if (isFile && files.Count < MaxFiles && Shorten(basic.FileName, MaxFileNameLength) is { } name)
                {
                    files.Add(name);
                }

                return (isFile, method);
            default:
                return (false, null);
        }
    }
}
