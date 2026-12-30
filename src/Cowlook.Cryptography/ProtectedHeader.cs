using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using MimeKit;

namespace Cowlook.Cryptography;

/// <summary>
/// The header of a message once more inside of what is signed or encrypted, so that nobody can change or read it on the way (RFC 9788, and
/// the draft before it that older programs follow).
/// </summary>
internal static partial class ProtectedHeader
{
    /// <summary>What everybody sees in place of a hidden subject.</summary>
    public const string HiddenSubject = "[...]";

    private const string Mode = "hp";
    private const string ModeBefore = "protected-headers";
    private const string LegacyDisplay = "hp-legacy-display";
    private const string LegacyClass = "header-protection-legacy-display";

    /// <summary>The date is not among them: a message that leaves at another time than planned gets another one after it was sealed.</summary>
    private static readonly string[] Fields = ["From", "To", "Cc", "Reply-To", "Message-ID", "In-Reply-To", "References", "Subject"];

    /// <summary>Copies the header into the body, before that is signed and encrypted.</summary>
    /// <param name="hidesSubject">Nobody but the recipients sees the subject.</param>
    /// <param name="showsInText">Programs that know nothing of a protected header show the hidden subject above the text. The others leave it out.</param>
    public static void Protect(MimeMessage message, MimeEntity body, bool isEncrypted, bool hidesSubject, bool showsInText)
    {
        var subject = message.Subject ?? "";
        foreach (var header in Fields.SelectMany(field => message.Headers.Where(header => header.Field.Equals(field, StringComparison.OrdinalIgnoreCase))).ToArray())
        {
            body.Headers.Add(header.Clone());
        }

        body.ContentType.Parameters[Mode] = isEncrypted ? "cipher" : "clear";
        body.ContentType.Parameters[ModeBefore] = "v1";
        if (hidesSubject)
        {
            message.Subject = HiddenSubject;
            if (showsInText && subject.Length > 0)
            {
                foreach (var part in FindTexts(body))
                {
                    Announce(part, subject);
                }
            }
        }

        if (!isEncrypted)
        {
            return;
        }

        // Says what could be seen on the way, so that the recipient can tell what was hidden.
        foreach (var header in Fields.SelectMany(field => message.Headers.Where(header => header.Field.Equals(field, StringComparison.OrdinalIgnoreCase))).ToArray())
        {
            body.Headers.Add("HP-Outer", $"{header.Field}: {Header.Unfold(Encoding.ASCII.GetString(header.RawValue)).Trim()}");
        }
    }

    /// <returns>The protected subject, or null if the program of the sender does not protect the header.</returns>
    public static string? ReadSubject(MimeEntity entity) =>
        entity.ContentType.Parameters.Contains(Mode) || entity.ContentType.Parameters.Contains(ModeBefore) ? entity.Headers[HeaderId.Subject] : null;

    /// <summary>Makes an ordinary message of one that was opened: the real subject above, and nothing twice.</summary>
    public static void Restore(MimeMessage message, MimeEntity body, string? subject)
    {
        if (body.ContentType.Parameters.Contains(Mode))
        {
            foreach (var part in FindTexts(body).Where(part => part.ContentType.Parameters.Contains(LegacyDisplay)))
            {
                Quieten(part);
            }
        }

        foreach (var header in body.Headers.Where(header => !header.Field.StartsWith("Content-", StringComparison.OrdinalIgnoreCase)).ToArray())
        {
            body.Headers.Remove(header);
        }

        if (subject is not null)
        {
            message.Subject = subject;
        }
    }

    /// <summary>The parts a mail program shows as the text.</summary>
    private static IEnumerable<TextPart> FindTexts(MimeEntity entity) => entity switch
    {
        TextPart text => (text.IsPlain || text.IsHtml) && !text.IsAttachment ? [text] : [],
        MultipartRelated related => related.Root is { } root ? FindTexts(root) : [],
        MultipartAlternative choices => choices.SelectMany(FindTexts),
        Multipart { Count: > 0 } mixed => FindTexts(mixed[0]),
        _ => []
    };

    private static void Announce(TextPart part, string subject)
    {
        var line = $"Subject: {subject.ReplaceLineEndings(" ")}";
        var text = part.Text;
        if (part.IsHtml)
        {
            var start = BodyStart().Match(text) is { Success: true } body ? body.Index + body.Length : 0;
            text = text.Insert(start, $"<div class=\"{LegacyClass}\"><pre>{WebUtility.HtmlEncode(line)}</pre></div>\r\n");
        }
        else
        {
            text = $"{line}\r\n\r\n{text}";
        }

        SetText(part, text);
        part.ContentType.Parameters[LegacyDisplay] = "1";
    }

    private static void Quieten(TextPart part)
    {
        var text = part.Text;
        if (part.IsHtml)
        {
            var start = text.IndexOf($"<div class=\"{LegacyClass}\">", StringComparison.Ordinal);
            var end = start < 0 ? -1 : text.IndexOf("</div>", start, StringComparison.OrdinalIgnoreCase);
            text = end < 0 ? text : text.Remove(start, end + 6 - start);
        }
        else if (EmptyLine().Match(text) is { Success: true } line)
        {
            text = text[(line.Index + line.Length)..];
        }

        SetText(part, text);
    }

    private static void SetText(TextPart part, string text)
    {
        part.SetText(Encoding.UTF8, text);
        part.ContentTransferEncoding = ContentEncoding.QuotedPrintable;
    }

    [GeneratedRegex("<body[^>]*>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BodyStart();

    [GeneratedRegex(@"\r?\n\r?\n", RegexOptions.CultureInvariant)]
    private static partial Regex EmptyLine();
}
