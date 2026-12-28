using System.Text;
using Cowlook.Core.Rendering;
using Xunit;

namespace Cowlook.Rendering.Tests;

public sealed class MessageTests
{
    private static readonly string Png = Convert.ToBase64String(Services.Png);

    [Fact]
    public void Html_wins_over_plain_text_and_both_are_delivered()
    {
        var message = Services.Render("""
            Subject: x
            MIME-Version: 1.0
            Content-Type: multipart/alternative; boundary=b

            --b
            Content-Type: text/plain; charset=utf-8

            The text
            --b
            Content-Type: text/html; charset=utf-8

            <p>The markup</p>
            --b--
            """);
        Assert.Equal((RenderState.Ok, RenderSource.Html, "The text"), (message.Body.State, message.Body.Source, message.Body.Text));
        Assert.Equal("The markup", TextOf(message));
        Assert.Empty(message.Content.Attachments);
    }

    [Fact]
    public void Text_only_shows_the_plain_text()
    {
        var body = Services.Render("""
            Content-Type: multipart/alternative; boundary=b

            --b
            Content-Type: text/plain

            The text
            --b
            Content-Type: text/html

            <p>The markup</p>
            --b--
            """, Services.Blocked with { TextOnly = true }).Body;
        Assert.Equal((RenderSource.PlainText, "The text"), (body.Source, Frame.AssertHarmless(body.Html).Body!.TextContent));

        var derived = Services.RenderHtml("<h1>Only</h1><p>markup</p>", Services.Blocked with { TextOnly = true });
        Assert.Equal((RenderState.Ok, RenderSource.HtmlAsText), (derived.State, derived.Source));
        Assert.Equal("Only\n\nmarkup", derived.Text);
        Assert.Empty(Frame.AssertHarmless(derived.Html).QuerySelectorAll("h1"));
    }

    [Fact]
    public void A_message_without_mime_is_plain_text()
    {
        var message = Services.Render("""
            From: a@x.example
            Subject: old

            Hello <b>you</b>
            """);
        Assert.Equal((RenderState.Ok, RenderSource.PlainText), (message.Body.State, message.Body.Source));
        Assert.Equal("Hello <b>you</b>", TextOf(message));
    }

    [Fact]
    public void Images_of_a_related_group_are_shown_and_the_rest_is_attached()
    {
        var message = Services.Render($$"""
            Content-Type: multipart/mixed; boundary=m

            --m
            Content-Type: multipart/related; boundary=r; type="text/html"

            --r
            Content-Type: text/html

            <img src="cid:one@x"><img src="cid:three@x">
            --r
            Content-Type: application/octet-stream; name=one.png
            Content-Transfer-Encoding: base64
            Content-ID: <one@x>

            {{Png}}
            --r
            Content-Type: image/png; name=two.png
            Content-Transfer-Encoding: base64
            Content-ID: <two@x>

            {{Png}}
            --r
            Content-Type: image/png; name=three.png
            Content-ID: <three@x>

            <svg onload=alert(1)>
            --r--
            --m
            Content-Type: application/pdf; name="Report.pdf"
            Content-Disposition: attachment; filename="Report 1.pdf"
            Content-Transfer-Encoding: base64

            JVBERi0=
            --m--
            """);
        Assert.Equal([Services.ImageSource + "parts/42/1.2", null],
            Frame.AssertHarmless(message.Body.Html).QuerySelectorAll("img").Select(image => image.GetAttribute("src")));

        // An image the text does not mention is offered, and so is one that is none.
        Assert.Equal([("1.2", "one.png", true), ("1.3", "two.png", false), ("1.4", "three.png", false), ("2", "Report 1.pdf", false)],
            message.Content.Attachments.Select(part => (part.PartId, part.Name, part.IsInline)));
        Assert.Equal(("application/pdf", 6L), (message.Content.Attachments[3].MediaType, message.Content.Attachments[3].Size));
    }

    [Fact]
    public void Text_around_an_attachment_is_one_body()
    {
        var message = Services.Render("""
            Content-Type: multipart/alternative; boundary=a

            --a
            Content-Type: text/plain

            Before and after
            --a
            Content-Type: multipart/mixed; boundary=m

            --m
            Content-Type: text/html

            <body bgcolor="#eeeeee"><style>p{color:red}</style><p>Before</p>
            --m
            Content-Type: application/pdf; name=x.pdf

            x
            --m
            Content-Type: text/html

            <body style="color:blue"><base href="http://b.example/"><p>and <a href="y">after</a></p>
            --m--
            --a--
            """);
        var document = Frame.AssertHarmless(message.Body.Html);
        Assert.Equal(["Before", "and after"], document.QuerySelectorAll("p").Select(element => element.TextContent));
        Assert.Equal(["background-color: rgba(238, 238, 238, 1);", "color: rgba(0, 0, 255, 1);"],
            document.Body!.Children.Select(element => element.GetAttribute("style")));
        Assert.Equal("http://b.example/y", document.QuerySelector("a")!.GetAttribute("href"));
        Assert.Equal("Before and after", message.Body.Text);
        Assert.Equal("2.2", Assert.Single(message.Content.Attachments).PartId);
    }

    [Fact]
    public void Plain_text_beside_html_is_shown_with_it()
    {
        var message = Services.Render("""
            Content-Type: multipart/mixed; boundary=m

            --m
            Content-Type: text/html

            <p>Message</p>
            --m
            Content-Type: text/plain

            -- 
            footer of the <list>
            --m--
            """);
        Assert.Equal("Message\n\n-- \nfooter of the <list>", message.Body.Text);
        Assert.EndsWith("footer of the <list>", TextOf(message), StringComparison.Ordinal);
        Assert.Equal(RenderSource.Html, message.Body.Source);
    }

    [Fact]
    public void An_embedded_message_is_an_attachment_named_after_its_subject()
    {
        const string Embedded = "Subject: =?utf-8?q?R=C3=A9sum=C3=A9=3A?= a/b\r\nContent-Type: multipart/mixed; boundary=i\r\n\r\n--i\r\n\r\ninner\r\n--i\r\nContent-Type: image/png; name=z.png\r\n\r\nx\r\n--i--";
        var raw = $"Content-Type: multipart/mixed; boundary=m\r\n\r\n--m\r\n\r\nouter\r\n--m\r\nContent-Type: message/rfc822\r\n\r\n{Embedded}\r\n--m--\r\n";
        var message = Services.Render(raw);
        Assert.Equal("outer", message.Body.Text);
        var attachment = Assert.Single(message.Content.Attachments);
        Assert.Equal(("2", "R\u00E9sum\u00E9: ab.eml", "message/rfc822", true), (attachment.PartId, attachment.Name, attachment.MediaType, attachment.IsMessage));
        Assert.Equal(Embedded, Read(raw, "2"));
        Assert.Equal("inner", Read(raw, "2.1"));
        Assert.Null(Services.Get<IMessageReader>().OpenPart(Services.Raw(raw), "3"));
    }

    [Theory]
    [InlineData("REQUEST", InvitationKind.Invitation)]
    [InlineData("reply", InvitationKind.Response)]
    [InlineData("CANCEL", InvitationKind.Cancellation)]
    [InlineData("COUNTER", InvitationKind.Other)]
    public void An_invitation_is_marked_and_not_read(string method, InvitationKind kind)
    {
        var message = Services.Render($"""
            Content-Type: multipart/alternative; boundary=b

            --b
            Content-Type: text/plain

            Meeting
            --b
            Content-Type: text/calendar; charset=utf-8; method={method}

            BEGIN:VCALENDAR
            --b--
            """);
        Assert.Equal(new InvitationMarker("2", kind), message.Content.Invitation);
        Assert.Equal("Meeting", message.Body.Text);
        Assert.Equal("invite.ics", Assert.Single(message.Content.Attachments).Name);
    }

    [Fact]
    public void A_calendar_file_without_a_method_is_no_invitation() => Assert.Null(Services.Render("""
        Content-Type: text/calendar; name=x.ics

        BEGIN:VCALENDAR
        """).Content.Invitation);

    [Fact]
    public void A_signed_message_is_labelled_and_shown()
    {
        var message = Services.Render("""
            Content-Type: multipart/signed; boundary=b; protocol="application/pkcs7-signature"

            --b
            Content-Type: text/plain

            Signed text
            --b
            Content-Type: application/pkcs7-signature; name=smime.p7s

            x
            --b--
            """);
        Assert.Equal((true, false, "Signed text"), (message.Content.IsSigned, message.Content.IsEncrypted, message.Body.Text));
        Assert.Empty(message.Content.Attachments);
    }

    [Theory]
    [InlineData("Content-Type: multipart/encrypted; boundary=b; protocol=\"application/pgp-encrypted\"\n\n--b\nContent-Type: application/pgp-encrypted\n\nVersion: 1\n--b\nContent-Type: application/octet-stream; name=x.asc\n\nx\n--b--")]
    [InlineData("Content-Type: application/pkcs7-mime; smime-type=enveloped-data; name=smime.p7m\nContent-Transfer-Encoding: base64\n\nAAAA")]
    public void An_encrypted_message_is_labelled_and_offered_as_a_file(string raw)
    {
        var message = Services.Render(raw);
        Assert.Equal((RenderState.Empty, true, ""), (message.Body.State, message.Content.IsEncrypted, message.Body.Html));
        Assert.NotEmpty(message.Content.Attachments);
    }

    [Fact]
    public void An_outlook_container_is_an_ordinary_file()
    {
        var message = Services.Render("""
            Content-Type: multipart/mixed; boundary=b

            --b

            Text
            --b
            Content-Type: application/ms-tnef; name=winmail.dat

            x
            --b--
            """);
        Assert.Equal(("winmail.dat", false), (Assert.Single(message.Content.Attachments).Name, message.Content.Attachments[0].IsMessage));
    }

    [Theory]
    [InlineData("iso-8859-1", new byte[] { 0x80, 0x20, 0xE4 }, "\u20AC \u00E4")]
    [InlineData("windows-1251", new byte[] { 0xCF, 0xF0, 0xE8 }, "\u041F\u0440\u0438")]
    [InlineData("shift_jis", new byte[] { 0x93, 0xFA, 0x96, 0x7B }, "\u65E5\u672C")]
    [InlineData("gb2312", new byte[] { 0xC4, 0xE3 }, "\u4F60")]
    [InlineData("iso-2022-jp", new byte[] { 0x1B, 0x24, 0x42, 0x46, 0x7C, 0x1B, 0x28, 0x42 }, "\u65E5")]
    [InlineData("utf-8", new byte[] { 0xEF, 0xBB, 0xBF, 0xC3, 0xA4 }, "\u00E4")]
    [InlineData("us-ascii", new byte[] { 0xC3, 0xA4 }, "\u00E4")]
    [InlineData("us-ascii", new byte[] { 0x61, 0xE4 }, "a\u00E4")]
    [InlineData("no-such-charset", new byte[] { 0xC3, 0xA4 }, "\u00E4")]
    [InlineData(null, new byte[] { 0xFF, 0xFE, 0xE4, 0x00 }, "\u00E4")]
    [InlineData("utf-7", new byte[] { 0x2B, 0x41, 0x44, 0x77, 0x2D }, "+ADw-")]
    public void Text_is_read_in_its_charset(string? charset, byte[] content, string expected) =>
        Assert.Equal(expected, Services.Get<IMessageRenderer>().RenderBody(new(new BodyPart(content, BodyKind.PlainText, charset)), Services.Blocked).Text);

    [Fact]
    public void Html_can_name_its_own_charset()
    {
        var body = new BodyPart(Encoding.Latin1.GetBytes("<meta http-equiv=Content-Type content='text/html; charset=windows-1251'><p>\u00CF"), BodyKind.Html);
        Assert.Equal("\u041F", Services.Get<IMessageRenderer>().RenderBody(new(body), Services.Blocked).Text);
    }

    [Theory]
    [InlineData("quoted-printable", "a =3D b=\r\n c", "a = b c")]
    [InlineData("base64", "YSBi\r\nIGM=", "a b c")]
    [InlineData("8bit", "a b c", "a b c")]
    [InlineData("nonsense", "a b c", "a b c")]
    public void The_transfer_encoding_is_removed(string encoding, string content, string expected) =>
        Assert.Equal(expected, Services.Render($"Content-Type: text/plain\nContent-Transfer-Encoding: {encoding}\n\n{content}").Body.Text);

    [Theory]
    [InlineData("attachment; filename=\"../../etc/passwd\"", "etcpasswd")]
    [InlineData("attachment; filename=\"C:\\\\Windows\\\\x.exe\"", "C:Windowsx.exe")]
    [InlineData("attachment; filename*=utf-8''Rechnung%E2%80%AEfdp.exe", "Rechnungfdp.exe")]
    [InlineData("attachment; filename*=utf-8''a%0D%0Ab%00.txt", "ab.txt")]
    [InlineData("attachment; filename=\"...\"", "attachment")]
    [InlineData("attachment", "attachment")]
    [InlineData("attachment; filename=\"=?utf-8?b?w7xiZXI=?=.txt\"", "\u00FCber.txt")]
    [InlineData("attachment; filename=\"<img src=x onerror=alert(1)>.html\"", "<img src=x onerror=alert(1)>.html")]
    public void A_file_name_is_made_safe(string disposition, string expected) => Assert.Equal(expected,
        Assert.Single(Services.Render($"Content-Type: application/x-test\nContent-Disposition: {disposition}\n\nx").Content.Attachments).Name);

    [Fact]
    public void A_long_file_name_keeps_its_extension()
    {
        var name = Assert.Single(Services.Render(
            $"Content-Type: application/pdf\nContent-Disposition: attachment; filename*=utf-8''{string.Concat(Enumerable.Repeat("%C3%A4", 200))}.pdf\n\nx").Content.Attachments).Name;
        Assert.InRange(Encoding.UTF8.GetByteCount(name), 250, 255);
        Assert.EndsWith("\u00E4.pdf", name, StringComparison.Ordinal);
    }

    [Fact]
    public void The_structure_alone_can_be_read()
    {
        var content = Services.Get<IMessageReader>().Read(Services.Raw($"""
            Content-Type: multipart/related; boundary=r

            --r
            Content-Type: text/html

            <p>x
            --r
            Content-Type: image/png
            Content-ID: <a@x>
            Content-Transfer-Encoding: base64

            {Png}
            --r--
            """));
        Assert.Equal(new MessageAttachment("2", "image.png", "image/png", 18, "a@x", IsInline: true, IsMessage: false), Assert.Single(content.Attachments));
    }

    [Fact]
    public void Parts_that_are_nested_too_deep_arrive_as_one_file()
    {
        var raw = new StringBuilder();
        for (var depth = 0; depth < 5_000; depth++)
        {
            raw.Append("Content-Type: multipart/mixed; boundary=b").Append(depth).Append("\r\n\r\n--b").Append(depth).Append("\r\n");
        }

        var message = Services.Render(raw + "\r\ndeep");
        Assert.Equal(RenderState.Empty, message.Body.State);
        Assert.Equal(RenderingLimits.MaxMimeDepth, Assert.Single(message.Content.Attachments).PartId.Split('.').Length);

        var messages = Services.Render(string.Concat(Enumerable.Repeat("Content-Type: message/rfc822\r\n\r\n", 5_000)));
        Assert.True(Assert.Single(messages.Content.Attachments).IsMessage);
    }

    [Fact]
    public void Parts_beyond_the_limit_are_ignored()
    {
        var raw = "Content-Type: multipart/mixed; boundary=b\r\n\r\n--b\r\n\r\nfirst\r\n" + string.Concat(Enumerable.Repeat("--b\r\nContent-Type: a/b\r\n\r\nx\r\n", 200_000)) + "--b--";
        var message = Services.Render(raw);
        Assert.True(message.Content.IsTruncated);
        Assert.Equal((RenderState.Ok, "first"), (message.Body.State, message.Body.Text));
        Assert.Equal(RenderingLimits.MaxParts - 2, message.Content.Attachments.Count);
    }

    [Fact]
    public void A_huge_header_field_ends_the_reading_and_nothing_else()
    {
        var message = Services.Render("X: " + new string('x', 1_000_000) + "\n\nBody");
        Assert.Equal((RenderState.Failed, true, ""), (message.Body.State, message.Content.IsTruncated, message.Body.Html));

        // The recipients of a message to many people need more than the 32 KiB the library permits.
        var many = string.Join(",\n ", Enumerable.Range(0, 500).Select(index => $"\"Somebody With A Name {index}\" <somebody.with.a.name.{index}@department.example>"));
        Assert.Equal("Body", Services.Render($"To: {many}\n\nBody").Body.Text);
    }

    [Theory]
    [InlineData("")]
    [InlineData("\n")]
    [InlineData("Subject: x\n\n")]
    [InlineData("Subject: x\n\n  \n \n")]
    [InlineData("Content-Type: multipart/mixed; boundary=b\n\n--b--")]
    [InlineData("Content-Type: multipart/mixed\n\nx")]
    [InlineData("Content-Type: multipart/alternative; boundary=b\n\n--b")]
    [InlineData("Content-Type: image/png\n\nx")]
    public void A_message_without_a_body_is_empty(string raw)
    {
        var body = Services.Render(raw).Body;
        Assert.Contains(body.State, (RenderState[])[RenderState.Empty, RenderState.Failed]);
        Assert.Equal(("", ""), (body.Html, body.Text));
    }

    [Fact]
    public void A_stream_has_to_be_seekable_and_stays_open()
    {
        using var stream = Services.Raw("Subject: x\n\nBody");
        stream.Position = 5;
        Assert.Equal("Body", Services.Get<IMessageRenderer>().Render(stream, Services.Blocked).Body.Text);
        Assert.Equal("Body", Services.Get<IMessageRenderer>().Render(stream, Services.Blocked).Body.Text);
        using var pipe = new System.IO.Compression.GZipStream(stream, System.IO.Compression.CompressionMode.Decompress, leaveOpen: true);
        Assert.Throws<ArgumentException>(() => Services.Get<IMessageReader>().Read(pipe));
    }

    [Fact]
    public void Changed_messages_never_make_the_reader_fail()
    {
        string[] fragments = ["--b", "--m\r\n", "\r\n\r\n", "\r\n", ":", ";", "\"", "=", "\0", "=?utf-8?b?", "?=", "Content-Type: ", "multipart/mixed; boundary=b\r\n",
            "multipart/alternative; boundary=\"\"\r\n", "message/rfc822\r\n\r\n", "text/html\r\n\r\n", "Content-Transfer-Encoding: base64\r\n", "Content-ID: <a>\r\n", "<img src=cid:a>",
            "charset=\"", "utf-16", "format=flowed", "Content-Disposition: attachment; filename*0*=utf-8''%", "filename*1=x", "begin 644 x\r\n", "x-uuencode"];
        string[] corpus =
        [
            $"Content-Type: multipart/mixed; boundary=m\r\n\r\n--m\r\nContent-Type: multipart/related; boundary=b\r\n\r\n--b\r\nContent-Type: text/html; charset=utf-8\r\n\r\n<img src=cid:a>\r\n--b\r\nContent-Type: image/png\r\nContent-ID: <a>\r\nContent-Transfer-Encoding: base64\r\n\r\n{Png}\r\n--b--\r\n--m\r\nContent-Type: message/rfc822\r\n\r\nSubject: y\r\n\r\nz\r\n--m--\r\n",
            "Content-Type: multipart/alternative; boundary=b\r\n\r\n--b\r\nContent-Type: text/plain; format=flowed; delsp=yes\r\n\r\n> a \r\n> b\r\n--b\r\nContent-Type: text/calendar; method=REQUEST\r\n\r\nBEGIN:VCALENDAR\r\n--b--\r\n",
            "From: a@b\r\nSubject: =?utf-8?q?x?=\r\nContent-Type: text/plain; charset=iso-2022-jp\r\nContent-Transfer-Encoding: quoted-printable\r\n\r\n=1B$B=46=7C=1B(B=\r\n"
        ];
        var mutator = new Mutator(5, corpus, fragments);
        for (var run = 0; run < 3_000; run++)
        {
            var raw = mutator.Next();
            var bytes = Encoding.Latin1.GetBytes(raw);
            try
            {
                var message = Services.Get<IMessageRenderer>().Render(new MemoryStream(bytes), Services.Blocked);
                Assert.Contains(message.Body.State, (RenderState[])[RenderState.Ok, RenderState.Empty, RenderState.Failed]);
                if (message.Body.State == RenderState.Ok)
                {
                    Frame.AssertHarmless(message.Body.Html);
                }

                Assert.True(Services.Get<IMessageReader>().ReadPreview(new MemoryStream(bytes)).Length <= RenderingLimits.MaxPreviewLength);
                Assert.All(message.Content.Attachments, part =>
                {
                    using var content = Services.Get<IMessageReader>().OpenPart(new MemoryStream(bytes), part.PartId);
                    content!.CopyTo(Stream.Null);
                });
            }
            catch (Exception exception)
            {
                Assert.Fail($"Run {run}: {exception}\n{raw}");
            }
        }
    }

    private static string TextOf(RenderedMessage message) => Frame.AssertHarmless(message.Body.Html).Body!.TextContent.Trim();

    private static string Read(string raw, string partId)
    {
        using var reader = new StreamReader(Services.Get<IMessageReader>().OpenPart(Services.Raw(raw), partId)!, Encoding.Latin1);
        return reader.ReadToEnd();
    }
}
