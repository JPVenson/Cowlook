using System.Globalization;
using System.Text;
using Cowlook.Core.Rendering;
using Cowlook.Rendering.Compose;
using Cowlook.Rendering.Html;
using Cowlook.Rendering.Mime;
using Cowlook.Rendering.Text;
using MimeKit;

namespace Cowlook.Rendering;

/// <summary>
/// Builds a message through the object model of MimeKit, never by joining strings (07-identities-and-sending, 9.1). Nothing is
/// written before every value was checked and every attachment is open.
/// </summary>
internal sealed class MessageComposer(HtmlPipeline pipeline) : IMessageComposer
{
    private const string DocumentStart =
        "<!DOCTYPE html>\r\n<html><head><meta http-equiv=\"Content-Type\" content=\"text/html; charset=utf-8\"></head><body>\r\n";

    private const string DocumentEnd = "\r\n</body></html>\r\n";

    private static readonly FormatOptions Format = CreateFormat();

    public async Task<ComposedMessage> ComposeAsync(
        OutgoingMessage message, OutgoingHtmlOptions options, Stream destination, CancellationToken cancellationToken)
    {
        using var target = CreateHeaders(message);
        var bcc = HeaderValues.Addresses(message.Bcc, nameof(message.Bcc)).ToArray();
        foreach (var attachment in message.Attachments)
        {
            CheckAttachment(attachment);
        }

        await using var parts = new ComposedParts();
        var html = message.HtmlBody is null ? null : CleanHtml(message, options, parts);
        await OpenAttachmentsAsync(message, html?.ContentIds ?? [], parts, cancellationToken);
        target.Body = CreateBody(message, html?.Html, parts);
        return await WriteAsync(target, bcc, destination, cancellationToken);
    }

    public async Task<ComposedMessage> ComposeReceiptAsync(OutgoingReceipt receipt, Stream destination, CancellationToken cancellationToken)
    {
        using var target = CreateHeaders(new()
        {
            From = receipt.From, To = [receipt.To], Subject = receipt.Subject, MessageId = receipt.MessageId, Date = receipt.Date, InReplyTo = receipt.OriginalMessageId,
            References = receipt.OriginalMessageId is { } original ? [original] : []
        });

        // No automatic reply answers it (RFC 3834).
        target.Headers.Add("Auto-Submitted", "auto-replied");
        var notification = new MessageDispositionNotification();
        notification.Fields.Add("Reporting-UA", "cowlook");
        notification.Fields.Add("Final-Recipient", $"rfc822;{target.From.Mailboxes.Single().GetAddress(idnEncode: true)}");
        if (HeaderValues.MessageId(receipt.OriginalMessageId) is { } id)
        {
            notification.Fields.Add("Original-Message-ID", $"<{id}>");
        }

        notification.Fields.Add("Disposition", receipt.IsAutomatic ? "automatic-action/MDN-sent-automatically; displayed" : "manual-action/MDN-sent-manually; displayed");
        target.Body = new MultipartReport("disposition-notification") { CreateText("plain", receipt.Text), notification };
        return await WriteAsync(target, [], destination, cancellationToken);
    }

    private static async Task<ComposedMessage> WriteAsync(MimeMessage target, MailboxAddress[] bcc, Stream destination, CancellationToken cancellationToken)
    {
        target.Prepare(EncodingConstraint.SevenBit);
        await using var output = new HashingStream(destination);
        await target.WriteToAsync(Format, output, cancellationToken);
        await output.FlushAsync(cancellationToken);
        return new(output.Length, output.GetHash(), GetRecipients(target, bcc), WriteBcc(bcc));
    }

    private static MimeMessage CreateHeaders(OutgoingMessage message)
    {
        var from = HeaderValues.Address(message.From, nameof(message.From));
        var target = new MimeMessage
        {
            Subject = HeaderValues.Text(message.Subject, nameof(message.Subject)),
            Date = message.Date.ToUniversalTime(),
            MessageId = HeaderValues.MessageId(message.MessageId)
                ?? throw new ComposeException(ComposeError.InvalidHeader, nameof(message.MessageId))
        };
        target.From.Add(from);
        target.To.AddRange(HeaderValues.Addresses(message.To, nameof(message.To)));
        target.Cc.AddRange(HeaderValues.Addresses(message.Cc, nameof(message.Cc)));
        var replyTo = HeaderValues.Addresses(message.ReplyTo, nameof(message.ReplyTo)).ToArray();
        if (replyTo.Any(address => !IsSame(address, from)))
        {
            target.ReplyTo.AddRange(replyTo);
        }

        if (message.Sender is not null && HeaderValues.Address(message.Sender, nameof(message.Sender)) is var sender && !IsSame(sender, from))
        {
            target.Sender = sender;
        }

        if (HeaderValues.MessageId(message.InReplyTo) is { } original)
        {
            target.InReplyTo = original;
        }

        target.References.AddRange(HeaderValues.References(message.References));
        if (message.Importance != OutgoingImportance.Normal)
        {
            var isHigh = message.Importance == OutgoingImportance.High;
            target.Importance = isHigh ? MessageImportance.High : MessageImportance.Low;
            target.XPriority = isHigh ? XMessagePriority.Highest : XMessagePriority.Lowest;
        }

        if (message.RequestsReceipt)
        {
            // Without the name, which nobody needs for a receipt.
            target.Headers.Add(HeaderId.DispositionNotificationTo, $"<{from.GetAddress(idnEncode: true)}>");
        }

        return target;
    }

    private static void CheckAttachment(OutgoingAttachment attachment)
    {
        HeaderValues.Text(attachment.Name, nameof(OutgoingMessage.Attachments));
        if (attachment.ContentId is { } id && !UrlPolicy.IsContentId(id))
        {
            throw new ComposeException(ComposeError.InvalidHeader, nameof(OutgoingMessage.Attachments));
        }
    }

    /// <summary>
    /// The last pass before the message leaves, whatever was done to the text before. Images inside data addresses become
    /// parts, because many mail programs do not show them otherwise.
    /// </summary>
    private PipelineResult CleanHtml(OutgoingMessage message, OutgoingHtmlOptions options, ComposedParts parts)
    {
        if (message.HtmlBody!.Length > RenderingLimits.MaxHtmlBytes)
        {
            throw new ComposeException(ComposeError.InvalidBody, nameof(message.HtmlBody));
        }

        var images = MessageSource.ById(message.Attachments.Where(attachment => attachment.ContentId is not null)
            .Select(attachment => new InlineImage(attachment.Name, attachment.ContentId!, attachment.MediaType)));
        try
        {
            return pipeline.Run([message.HtmlBody], new(RenderProfile.OutgoingQuote)
            {
                Outgoing = options,
                Images = images,
                EmbedImage = (mediaType, content) =>
                {
                    var number = (parts.Inline.Count + 1).ToString(CultureInfo.InvariantCulture);
                    var id = $"image{number}.{HeaderValues.MessageId(message.MessageId)}";
                    var name = $"image{number}.{mediaType[6..].Replace("jpeg", "jpg", StringComparison.Ordinal)}";
                    parts.Inline.Add(CreatePart(name, mediaType, new MemoryStream(content), id));
                    return id;
                }
            });
        }
        catch (RenderAbortException exception)
        {
            throw new ComposeException(ComposeError.InvalidBody, nameof(message.HtmlBody), exception);
        }
    }

    private static async Task OpenAttachmentsAsync(
        OutgoingMessage message, IReadOnlyList<string> shown, ComposedParts parts, CancellationToken cancellationToken)
    {
        foreach (var attachment in message.Attachments)
        {
            var stream = await attachment.OpenAsync(cancellationToken);
            parts.Track(stream);
            var isInline = attachment.ContentId is not null && shown.Contains(attachment.ContentId, StringComparer.OrdinalIgnoreCase);
            (isInline ? parts.Inline : parts.Attached).Add(
                CreatePart(attachment.Name, attachment.MediaType, stream, isInline ? attachment.ContentId : null));
        }
    }

    private static MimePart CreatePart(string name, string mediaType, Stream content, string? contentId)
    {
        var type = ContentType.TryParse(mediaType, out var parsed) && !parsed.IsMimeType("multipart", "*") && !parsed.IsMimeType("message", "*")
            ? parsed : new("application", "octet-stream");
        type.Parameters.Remove("name");
        var part = new MimePart(type)
        {
            Content = new MimeContent(content),
            ContentTransferEncoding = ContentEncoding.Base64,
            ContentDisposition = new(contentId is null ? ContentDisposition.Attachment : ContentDisposition.Inline)
        };
        part.FileName = AttachmentName.Clean(name) is { Length: > 0 } clean ? clean : "attachment";
        if (contentId is not null)
        {
            part.ContentId = contentId;
        }

        return part;
    }

    private static MimeEntity CreateBody(OutgoingMessage message, string? html, ComposedParts parts)
    {
        var text = message.TextBody ?? (html is null ? "" : HtmlToPlainText.Convert(html));
        MimeEntity body = CreateText("plain", text);
        if (html is not null)
        {
            MimeEntity rich = CreateText("html", DocumentStart + html + DocumentEnd);
            if (parts.Inline.Count > 0)
            {
                var related = new Multipart("related") { rich };
                related.ContentType.Parameters["type"] = "text/html";
                parts.Inline.ForEach(related.Add);
                rich = related;
            }

            body = new MultipartAlternative { body, rich };
        }

        if (message.Calendar is { } calendar)
        {
            // The last of the alternatives is the one a program prefers if it can.
            var part = CreateText("calendar", calendar.Text);
            part.ContentType.Parameters["method"] = calendar.Method;
            body = body is MultipartAlternative alternative ? alternative : new MultipartAlternative { body };
            ((MultipartAlternative)body).Add(part);
        }

        if (parts.Attached.Count == 0)
        {
            return body;
        }

        var mixed = new Multipart("mixed") { body };
        parts.Attached.ForEach(mixed.Add);
        return mixed;
    }

    private static TextPart CreateText(string subtype, string text)
    {
        var part = new TextPart(subtype);
        part.SetText(Encoding.UTF8, text.Replace("\0", "", StringComparison.Ordinal).ReplaceLineEndings("\r\n"));
        return part;
    }

    private static string[] GetRecipients(MimeMessage message, IEnumerable<MailboxAddress> bcc) =>
        [.. message.To.Mailboxes.Concat(message.Cc.Mailboxes).Concat(bcc)
            .Select(address => address.GetAddress(idnEncode: true)).Distinct(StringComparer.OrdinalIgnoreCase)];

    private static string? WriteBcc(MailboxAddress[] bcc)
    {
        if (bcc.Length == 0)
        {
            return null;
        }

        using var message = new MimeMessage();
        message.Headers.Clear();
        message.Bcc.AddRange(bcc);
        using var target = new MemoryStream();
        var format = Format.Clone();
        format.HiddenHeaders.Clear();
        message.Headers.WriteTo(format, target);

        // The library ends the header block with an empty line, which would cut off the fields that follow.
        return Encoding.ASCII.GetString(target.ToArray()).TrimEnd() + "\r\n";
    }

    private static bool IsSame(MailboxAddress left, MailboxAddress right) =>
        left.Address.Equals(right.Address, StringComparison.OrdinalIgnoreCase);

    private static FormatOptions CreateFormat()
    {
        var format = FormatOptions.Default.Clone();
        format.NewLineFormat = NewLineFormat.Dos;
        format.International = false;
        format.HiddenHeaders.Add(HeaderId.Bcc);
        format.HiddenHeaders.Add(HeaderId.ResentBcc);
        return format;
    }
}
