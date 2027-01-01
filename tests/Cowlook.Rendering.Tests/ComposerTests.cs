using System.Security.Cryptography;
using System.Text;
using Cowlook.Core.Rendering;
using MimeKit;
using Xunit;

namespace Cowlook.Rendering.Tests;

public sealed class ComposerTests
{
    private static readonly OutgoingMessage Simple = new()
    {
        From = new("Anna Example", "anna@example.org"),
        To = [new(null, "bob@example.net")],
        Subject = "Hello",
        MessageId = "1a2b@example.org",
        Date = new(2026, 12, 27, 14, 30, 0, TimeSpan.FromHours(1)),
        TextBody = "Hi Bob"
    };

    [Fact]
    public async Task A_simple_message_has_the_expected_fields_and_no_others()
    {
        var (raw, message, result) = await Compose(Simple);
        Assert.Equal(["Date", "From", "Message-Id", "MIME-Version", "Subject", "To"],
            message.Headers.Select(header => header.Field).Where(field => !field.StartsWith("Content-", StringComparison.Ordinal)).Order(StringComparer.OrdinalIgnoreCase));
        Assert.Contains("\r\nFrom: Anna Example <anna@example.org>\r\n", "\r\n" + raw, StringComparison.Ordinal);
        Assert.Contains("\r\nDate: Sun, 27 Dec 2026 13:30:00 +0000\r\n", "\r\n" + raw, StringComparison.Ordinal);
        Assert.Equal(("1a2b@example.org", "Hi Bob"), (message.MessageId, message.TextBody!.Trim()));
        Assert.Equal((raw.Length, Convert.ToHexStringLower(SHA256.HashData(Encoding.Latin1.GetBytes(raw)))), (result.Size, result.Sha256));
        Assert.Equal("bob@example.net", Assert.Single(result.Recipients));
        Assert.Null(result.BccHeader);
    }

    [Theory]
    [InlineData("1@example.net", true)]
    [InlineData("a b>\r\nBcc: x@example.net", false)]
    public async Task A_receipt_names_the_original_and_says_who_decided(string original, bool isNamed)
    {
        using var stream = new MemoryStream();
        var result = await Services.Get<IMessageComposer>().ComposeReceiptAsync(new(new("Anna", "anna@m\u00FCller.example"), new("Bob", "bob@example.net"), "Read: \u00DCbersicht", "r@example.org", Simple.Date,
            "Opened \u00DC", original, IsAutomatic: true), stream, TestContext.Current.CancellationToken);
        var message = Parse(Encoding.Latin1.GetString(stream.ToArray()));
        var report = Assert.IsType<MultipartReport>(message.Body);
        var fields = Assert.IsType<MessageDispositionNotification>(report[1]).Fields;
        Assert.Equal(("Read: \u00DCbersicht", "Opened \u00DC", 2), (message.Subject, ((TextPart)report[0]).Text.Trim(), report.Count));
        Assert.Equal(("rfc822;anna@xn--mller-kva.example", isNamed ? "<1@example.net>" : null, "automatic-action/MDN-sent-automatically; displayed"),
            (fields["Final-Recipient"], fields["Original-Message-ID"], fields["Disposition"]));
        Assert.Equal((isNamed ? original : null, 0), (message.InReplyTo, message.Bcc.Count));
        Assert.Equal(["bob@example.net"], result.Recipients);
    }

    [Fact]
    public async Task Hidden_recipients_are_named_in_the_envelope_only()
    {
        var (raw, message, result) = await Compose(Simple with
        {
            Cc = [new("Carl", "carl@example.net"), new(null, "BOB@example.net")],
            Bcc = [new("Dörte", "doerte@b\u00FCcher.example"), new(null, "carl@example.net")]
        });
        Assert.Equal(["bob@example.net", "carl@example.net", "doerte@xn--bcher-kva.example"], result.Recipients);
        Assert.Empty(message.Bcc);
        Assert.DoesNotContain("bcc", raw, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("doerte", raw, StringComparison.OrdinalIgnoreCase);

        // The copy for the Sent folder is the same message behind this one field.
        var copy = Parse(result.BccHeader + raw);
        Assert.Equal(["doerte@xn--bcher-kva.example", "carl@example.net"], copy.Bcc.Mailboxes.Select(address => address.Address));
        Assert.Equal(("Hello", "Hi Bob"), (copy.Subject, copy.TextBody!.Trim()));
        Assert.EndsWith("\r\n", result.BccHeader, StringComparison.Ordinal);
        Assert.False(result.BccHeader!.EndsWith("\r\n\r\n", StringComparison.Ordinal));
    }

    [Fact]
    public async Task International_text_arrives_and_only_ascii_is_written()
    {
        const string Subject = "\u00DCbersicht \u65E5\u672C\u8A9E \U0001F600 \u0627\u0644\u0639\u0631\u0628\u064A\u0629 and quite a lot of further words, so that the field has to be folded";
        var (raw, message, _) = await Compose(Simple with
        {
            From = new("M\u00FCller, J\u00F6rg \"JM\"", "jm@m\u00FCller.example"),
            Subject = Subject,
            TextBody = "\u00C4rger\n\u65E5\u672C\n" + new string('x', 2_000),
            HtmlBody = "<p>\u00C4rger \u65E5\u672C</p>",
            Attachments = [File("\u00DCbersicht \u65E5\u672C.pdf", "application/pdf", "x")]
        });
        Assert.All(raw, c => Assert.True(char.IsAscii(c)));
        Assert.All(raw.Split("\r\n"), line => Assert.True(line.Length <= 998 && !line.Contains('\n') && !line.Contains('\r')));
        Assert.Equal(Subject, message.Subject);
        var from = Assert.Single(message.From.Mailboxes);
        Assert.Equal(("M\u00FCller, J\u00F6rg \"JM\"", "jm@xn--mller-kva.example"), (from.Name, from.Address));
        Assert.StartsWith("\u00C4rger\n\u65E5\u672C\n", message.TextBody!.ReplaceLineEndings("\n"), StringComparison.Ordinal);
        Assert.Contains("<p>\u00C4rger \u65E5\u672C</p>", message.HtmlBody, StringComparison.Ordinal);
        Assert.Equal("\u00DCbersicht \u65E5\u672C.pdf", Assert.Single(message.Attachments.OfType<MimePart>()).FileName);
    }

    [Theory]
    [InlineData("a\r\nBcc: evil@example.net")]
    [InlineData("a\nX: y")]
    [InlineData("a\rX: y")]
    [InlineData("a\0b")]
    [InlineData("a\u2028b")]
    [InlineData("a\u0085b")]
    public async Task A_line_break_in_a_header_is_refused(string value)
    {
        foreach (var (message, field) in ((OutgoingMessage, string)[])
        [
            (Simple with { Subject = value }, "Subject"),
            (Simple with { From = new(value, "anna@example.org") }, "From"),
            (Simple with { From = new(null, value + "@example.org") }, "From"),
            (Simple with { To = [new(value, "bob@example.net")] }, "To"),
            (Simple with { Cc = [new(null, "bob@example.net" + value)] }, "Cc"),
            (Simple with { Bcc = [new(value, "bob@example.net")] }, "Bcc"),
            (Simple with { ReplyTo = [new(value, "bob@example.net")] }, "ReplyTo"),
            (Simple with { Sender = new(value, "bob@example.net") }, "Sender"),
            (Simple with { MessageId = value + "@example.org" }, "MessageId"),
            (Simple with { Attachments = [File(value, "text/plain", "x")] }, "Attachments"),
            (Simple with { Attachments = [File("x", "text/plain", "x") with { ContentId = value }] }, "Attachments")
        ])
        {
            using var target = new MemoryStream();
            var error = await Assert.ThrowsAsync<ComposeException>(() => Write(message, OutgoingHtmlOptions.Default, target));
            Assert.Equal((ComposeError.InvalidHeader, field), (error.Error, error.Field));
            Assert.DoesNotContain("evil", error.ToString(), StringComparison.Ordinal);
            Assert.Equal(0, target.Length);
        }
    }

    [Fact]
    public async Task A_hostile_original_cannot_reach_the_headers_of_a_reply()
    {
        var (raw, message, _) = await Compose(Simple with
        {
            InReplyTo = "<x@y>\r\nBcc: evil@example.net",
            References = ["<first@x>", "a b@c", "<evil@x>\r\nX-Evil: 1", "no-id", "second@x", "<first@x>"],
            Attachments = [File("x.bin", "text/html\r\nX-Evil: 1", "x")]
        });
        Assert.DoesNotContain("evil", raw, StringComparison.OrdinalIgnoreCase);
        Assert.Null(message.InReplyTo);
        Assert.Equal(["first@x", "second@x"], message.References);

        (_, message, _) = await Compose(Simple with
        {
            InReplyTo = "<last@x>",
            References = [.. Enumerable.Range(0, 200).Select(index => $"<{index}@x>")]
        });
        Assert.Equal(("last@x", 50, "0@x", "199@x"), (message.InReplyTo, message.References.Count, message.References[0], message.References[^1]));
    }

    [Theory]
    [InlineData("")]
    [InlineData("anna")]
    [InlineData("@example.org")]
    [InlineData("anna@")]
    [InlineData("a@b@c.example")]
    [InlineData("a@x.example, b@x.example")]
    [InlineData("Anna <a@x.example>")]
    [InlineData("<a@x.example>")]
    [InlineData("a b@x.example")]
    [InlineData("a@x example")]
    [InlineData("a@-x-.example")]
    [InlineData("a(comment)@x.example")]
    [InlineData("\u00E4@x.example")]
    [InlineData("group: a@x.example;")]
    public async Task An_address_has_to_be_one_mailbox(string address)
    {
        var error = await Assert.ThrowsAsync<ComposeException>(() => Compose(Simple with { To = [new(null, address)] }));
        Assert.Equal((ComposeError.InvalidAddress, "To"), (error.Error, error.Field));
    }

    [Theory]
    [InlineData("o'neil+tag@x.example")]
    [InlineData("\"a b\"@x.example")]
    [InlineData("a@[192.0.2.1]")]
    [InlineData("a@x_y.example")]
    public async Task Unusual_addresses_are_accepted(string address)
    {
        if (address.Contains('_', StringComparison.Ordinal))
        {
            // An underscore is no letter of a host name, and no mail server is found under such a name.
            await Assert.ThrowsAsync<ComposeException>(() => Compose(Simple with { To = [new(null, address)] }));
            return;
        }

        var (_, message, result) = await Compose(Simple with { To = [new("X", address)] });
        Assert.Equal(address, Assert.Single(message.To.Mailboxes).Address);
        Assert.Equal([address], result.Recipients);
    }

    [Fact]
    public async Task Replies_and_the_real_sender_are_named_only_when_they_differ()
    {
        var (_, message, _) = await Compose(Simple with { ReplyTo = [new("A", "ANNA@example.org")], Sender = new(null, "anna@example.org") });
        Assert.Empty(message.ReplyTo);
        Assert.Null(message.Sender);
        (_, message, _) = await Compose(Simple with { ReplyTo = [new("Team", "team@example.org")], Sender = new(null, "box@example.org"), Importance = OutgoingImportance.High });
        Assert.Equal(("team@example.org", "box@example.org"), (Assert.Single(message.ReplyTo.Mailboxes).Address, message.Sender!.Address));
        Assert.Equal((MessageImportance.High, XMessagePriority.Highest), (message.Importance, message.XPriority));
    }

    [Fact]
    public async Task Html_carries_its_text_its_images_and_the_files()
    {
        var png = Convert.ToBase64String(Services.Png);
        var (_, message, _) = await Compose(Simple with
        {
            TextBody = null,
            HtmlBody = $"""
                <p onclick="x()">Hello <b>Bob</b> <a href="https://example.org/">site</a></p><script>x</script>
                <img src="cid:Logo@x"><img src="data:image/png;base64,{png}"><img src="cid:missing@x"><img src="https://mail.example/api/v1/images/blobs/1">
                """,
            Attachments = [File("logo.png", "image/png", "logo") with { ContentId = "logo@x" }, File("unused.png", "image/png", "u") with { ContentId = "unused@x" }, File("a.txt", "text/plain; charset=x", "text")]
        }, new() { PublicUrls = [new("https://mail.example/")] });

        var mixed = Assert.IsType<Multipart>(message.Body, exactMatch: false);
        Assert.Equal("mixed", mixed.ContentType.MediaSubtype);
        var alternative = Assert.IsType<MultipartAlternative>(mixed[0]);
        var related = Assert.IsType<Multipart>(alternative[1], exactMatch: false);
        Assert.Equal(("plain", "related"), (alternative[0].ContentType.MediaSubtype, related.ContentType.MediaSubtype));
        Assert.StartsWith("Hello Bob site (https://example.org/)", message.TextBody, StringComparison.Ordinal);

        var html = Frame.Parse(message.HtmlBody!);
        Assert.StartsWith("<!DOCTYPE html>", message.HtmlBody, StringComparison.Ordinal);
        Assert.Empty(html.QuerySelectorAll("script, [onclick]"));
        Assert.Equal(["cid:logo@x", "cid:image1.1a2b@example.org", null, null], html.QuerySelectorAll("img").Select(image => image.GetAttribute("src")));
        Assert.Equal(["image1.1a2b@example.org", "logo@x"], related.Skip(1).Select(part => part.ContentId));
        Assert.All(related.Skip(1), part => Assert.Equal("inline", part.ContentDisposition!.Disposition));
        Assert.Equal(Services.Png, ContentOf(related[1]));
        Assert.Equal("logo"u8.ToArray(), ContentOf(related[2]));

        // An image the text no longer shows is not lost silently.
        Assert.Equal([("unused.png", "attachment"), ("a.txt", "attachment")], mixed.Skip(1).Select(part => (((MimePart)part).FileName!, part.ContentDisposition!.Disposition)));
        Assert.All(mixed.Skip(1), part => Assert.Null(part.ContentId));
        Assert.All(message.BodyParts.OfType<MimePart>(), part => Assert.Contains(part.ContentTransferEncoding,
            (ContentEncoding[])[ContentEncoding.Unspecified, ContentEncoding.SevenBit, ContentEncoding.QuotedPrintable, ContentEncoding.Base64]));
    }

    [Fact]
    public async Task A_reply_with_its_quote_can_be_read_again()
    {
        var original = Services.Get<IQuoteRenderer>().RenderQuote(Services.Raw("Content-Type: text/html\n\n<style>.a{color:red}</style><p class=a>Original</p>"),
            new() { Header = [new("From", "B\u00F6b")] });
        var reply = Services.CleanOutgoing("<p>Answer</p>");
        var (raw, _, _) = await Compose(Simple with { TextBody = null, HtmlBody = reply.Html + original.Html });
        var body = Services.Get<IMessageRenderer>().Render(new MemoryStream(Encoding.Latin1.GetBytes(raw)), Services.Blocked).Body;
        var document = Frame.AssertHarmless(body.Html);
        Assert.Equal((RenderState.Ok, "Original"), (body.State, document.QuerySelector(".cowlook-quote p.a")!.TextContent));
        Assert.Contains(".a{color: rgba(255, 0, 0, 1);}", body.Html, StringComparison.Ordinal);
        Assert.Contains("From: B\u00F6b", body.Text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("multipart/mixed; boundary=x")]
    [InlineData("message/rfc822")]
    [InlineData("")]
    [InlineData("nonsense")]
    public async Task An_attachment_that_would_change_the_structure_is_sent_as_a_file(string mediaType)
    {
        var (_, message, _) = await Compose(Simple with { Attachments = [File("x.eml", mediaType, "Subject: y\r\n\r\n--x\r\n")] });
        var part = Assert.IsType<MimePart>(((Multipart)message.Body!)[1]);
        Assert.Equal(("application/octet-stream", "x.eml"), (part.ContentType.MimeType, part.FileName));
        Assert.Equal("Subject: y\r\n\r\n--x\r\n"u8.ToArray(), ContentOf(part));
    }

    [Fact]
    public async Task Attachments_are_streamed_and_closed()
    {
        const int Size = 40 * 1024 * 1024;
        var file = new ZeroStream(Size);
        var target = new CountingStream(file);
        var result = await Write(Simple with { Attachments = [new("big.bin", "application/octet-stream", _ => Task.FromResult<Stream>(file))] }, OutgoingHtmlOptions.Default, target);
        Assert.InRange(result.Size, (long)Size * 4 / 3, (long)Size * 3 / 2);
        Assert.Equal(target.Length, result.Size);

        // What was read and not yet written has to be somewhere in memory.
        Assert.InRange(target.MaxPending, 0, 256 * 1024);
        Assert.True(file.IsClosed);
        Assert.False(target.IsClosed);
    }

    [Fact]
    public async Task Nothing_is_written_when_a_file_cannot_be_opened_or_the_html_is_refused()
    {
        using var target = new MemoryStream();
        var first = new ZeroStream(1);
        await Assert.ThrowsAsync<FileNotFoundException>(() => Write(Simple with
        {
            Attachments = [new("a", "a/b", _ => Task.FromResult<Stream>(first)), new("b", "a/b", _ => throw new FileNotFoundException())]
        }, OutgoingHtmlOptions.Default, target));
        Assert.True(first.IsClosed);
        var error = await Assert.ThrowsAsync<ComposeException>(() => Write(Simple with { HtmlBody = string.Concat(Enumerable.Repeat("<div>", 1_000)) }, OutgoingHtmlOptions.Default, target));
        Assert.Equal((ComposeError.InvalidBody, "HtmlBody"), (error.Error, error.Field));
        Assert.Equal(0, target.Length);
    }

    [Fact]
    public async Task A_message_to_many_people_can_be_read_again()
    {
        var (raw, message, result) = await Compose(Simple with
        {
            To = [.. Enumerable.Range(0, 500).Select(index => new OutgoingAddress($"Somebody With Umlaut \u00C4 {index}", $"somebody.{index}@department.example"))]
        });
        Assert.Equal((500, 500), (message.To.Count, result.Recipients.Count));
        Assert.Equal("Hi Bob", Services.Render(raw).Body.Text);
    }

    private static OutgoingAttachment File(string name, string mediaType, string content) =>
        new(name, mediaType, _ => Task.FromResult<Stream>(new MemoryStream(Encoding.UTF8.GetBytes(content))));

    private static async Task<(string Raw, MimeMessage Message, ComposedMessage Result)> Compose(OutgoingMessage message, OutgoingHtmlOptions? options = null)
    {
        using var target = new MemoryStream();
        var result = await Write(message, options ?? OutgoingHtmlOptions.Default, target);
        var raw = Encoding.Latin1.GetString(target.ToArray());
        return (raw, Parse(raw), result);
    }

    private static Task<ComposedMessage> Write(OutgoingMessage message, OutgoingHtmlOptions options, Stream target) =>
        Services.Get<IMessageComposer>().ComposeAsync(message, options, target, TestContext.Current.CancellationToken);

    private static MimeMessage Parse(string raw) =>
        MimeMessage.Load(new ParserOptions { MaxHeaderLength = 1_000_000 }, new MemoryStream(Encoding.Latin1.GetBytes(raw)));

    private static byte[] ContentOf(MimeEntity part)
    {
        using var target = new MemoryStream();
        ((MimePart)part).Content!.DecodeTo(target);
        return target.ToArray();
    }

    private sealed class ZeroStream(long length) : Stream
    {
        public bool IsClosed { get; private set; }

        public override bool CanRead => true;

        public override bool CanSeek => true;

        public override bool CanWrite => false;

        public override long Length => length;

        public override long Position { get; set; }

        public override int Read(byte[] buffer, int offset, int count)
        {
            var read = (int)Math.Min(count, length - Position);
            Array.Clear(buffer, offset, read);
            Position += read;
            return read;
        }

        public override long Seek(long offset, SeekOrigin origin) =>
            Position = offset + (origin == SeekOrigin.Begin ? 0 : origin == SeekOrigin.Current ? Position : length);

        public override void Flush() => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            IsClosed = true;
            base.Dispose(disposing);
        }
    }

    private sealed class CountingStream(Stream source) : Stream
    {
        private long _length;

        public long MaxPending { get; private set; }

        public bool IsClosed { get; private set; }

        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => _length;

        public override long Position { get => _length; set => throw new NotSupportedException(); }

        public override void Write(byte[] buffer, int offset, int count)
        {
            MaxPending = Math.Max(MaxPending, source.Position - (_length * 3 / 4));
            _length += count;
        }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            IsClosed = true;
            base.Dispose(disposing);
        }
    }
}
