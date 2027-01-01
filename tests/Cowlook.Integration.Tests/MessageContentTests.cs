using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using Cowlook.Contracts;
using Cowlook.Server.Services;
using Cowlook.Server.Services.Exports;
using Cowlook.Server.Services.Mail;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using MimeKit;
using Xunit;

namespace Cowlook.Integration.Tests;

/// <summary>What is inside of a message, on its way to a browser (architecture/10, sections 3 to 7).</summary>
public sealed class MessageContentTests(CowlookServer server)
{
    private static readonly byte[] Png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");
    private static readonly CowlookJsonContext Contract = CowlookJsonContext.Default;
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_message_opens_with_text_pictures_and_attachments()
    {
        var letter = MailServer.Letter("Report");
        letter.Cc.Add(MailboxAddress.Parse("cc@example.test"));
        letter.Body = new Multipart("mixed")
        {
            new MultipartRelated
            {
                new TextPart("html") { Text = "<p onclick=\"evil()\">Hello <b>you</b></p><script>evil()</script><img src=\"cid:logo@example\">" },
                new MimePart("image", "png") { ContentId = "logo@example", ContentDisposition = new(ContentDisposition.Inline), ContentTransferEncoding = ContentEncoding.Base64, Content = new MimeContent(new MemoryStream(Png)) }
            },
            Attachment("..\\..\\Plan \u202Efdp.exe", "application/pdf", [1, 2, 3]),
            Attachment("page.html", "text/html", Encoding.UTF8.GetBytes("<script>alert(1)</script>"))
        };
        var user = await TestUser.SignInAsync(server, letter);
        using var browser = user.OpenBrowser(server);
        var id = await FindIdAsync(browser);
        var body = (await browser.GetFromJsonAsync($"api/v1/messages/{id}/body", Contract.MessageBody, _token))!;
        Assert.Equal(("ok", "cc@example.test"), (body.Info.State, Assert.Single(body.Message.Cc).Address));
        Assert.Contains("<b>you</b>", body.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("evil", body.Html, StringComparison.Ordinal);
        Assert.True(body.Attachments.Any(attachment => attachment.IsInline), body.Html);
        var picture = Assert.Single(body.Attachments, attachment => attachment.IsInline);
        Assert.Contains($"http://localhost:5000/api/v1/images/parts/{id}/{picture.PartId}", body.Html, StringComparison.Ordinal);
        Assert.Contains("img-src http://localhost:5000/api/v1/images/", body.Html, StringComparison.Ordinal);

        // As the browser asks for them: without the headers of the API.
        using var plain = user.OpenBrowser(server, withApiHeaders: false);
        using var image = await plain.GetAsync($"api/v1/images/parts/{id}/{picture.PartId}", _token);
        Assert.Equal("image/png", image.Content.Headers.ContentType?.ToString());
        Assert.Equal(Png, await image.Content.ReadAsByteArrayAsync(_token));
        Assert.Equal("private, max-age=86400", image.Headers.CacheControl?.ToString().Replace("max-age=86400, private", "private, max-age=86400"));

        var page = body.Attachments.Single(attachment => attachment.MediaType == "text/html");
        foreach (var query in new[] { "", "?inline=true" })
        {
            using var download = await plain.GetAsync($"api/v1/messages/{id}/parts/{page.PartId}{query}", _token);
            if (query.Length != 0)
            {
                // What is no picture is never shown.
                Assert.Equal(HttpStatusCode.NotFound, download.StatusCode);
                continue;
            }

            Assert.Equal(("application/octet-stream", "attachment"), (download.Content.Headers.ContentType?.ToString(), download.Content.Headers.ContentDisposition?.DispositionType));
            Assert.True(download.Headers.CacheControl?.NoStore);
            Assert.Contains("sandbox", Assert.Single(download.Headers.GetValues("Content-Security-Policy")), StringComparison.Ordinal);
        }

        using var archive = await plain.GetAsync($"api/v1/messages/{id}/attachments/archive", _token);
        await using var zip = new ZipArchive(await archive.Content.ReadAsStreamAsync(_token), ZipArchiveMode.Read);
        Assert.Equal(["Plan fdp.exe", "page.html"], zip.Entries.Select(entry => entry.FullName).Order(StringComparer.Ordinal));

        using var source = await plain.GetAsync($"api/v1/messages/{id}/raw?inline=true", _token);
        Assert.Equal("text/plain; charset=utf-8", source.Content.Headers.ContentType?.ToString());
        Assert.StartsWith("From:", await source.Content.ReadAsStringAsync(_token), StringComparison.Ordinal);
        Assert.Contains("Hello", (await browser.GetFromJsonAsync($"api/v1/messages/{id}/body?text=true", Contract.MessageBody, _token))!.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_pdf_is_shown_only_if_it_is_one()
    {
        var letter = MailServer.Letter("Papers");
        letter.Body = new Multipart("mixed")
        {
            new TextPart("plain") { Text = "Hello" }, Attachment("plan.pdf", "application/pdf", "%PDF-1.7 real"u8.ToArray()), Attachment("fake.pdf", "application/pdf", "<script>alert(1)</script>"u8.ToArray()),
            Attachment("tool.exe", "application/pdf", "%PDF-1.7 program"u8.ToArray())
        };
        var user = await TestUser.SignInAsync(server, letter);
        using var browser = user.OpenBrowser(server);
        var id = await FindIdAsync(browser);
        var files = (await browser.GetFromJsonAsync($"api/v1/messages/{id}/body", Contract.MessageBody, _token))!.Attachments;
        Assert.Equal([("plan.pdf", true), ("fake.pdf", true), ("tool.exe", false)], files.Select(file => (file.Name, file.IsPdf)));
        using var plain = user.OpenBrowser(server, withApiHeaders: false);
        Assert.Equal(("application/pdf", "inline", true), await OpenAsync(files[0], "?pdf=true"));
        Assert.Equal(("application/octet-stream", "attachment", true), await OpenAsync(files[1], "?pdf=true"));
        Assert.Equal(("application/octet-stream", "attachment", true), await OpenAsync(files[0], ""));

        async Task<(string?, string?, bool)> OpenAsync(AttachmentSummary file, string query)
        {
            using var response = await plain.GetAsync($"api/v1/messages/{id}/parts/{file.PartId}{query}", _token);
            return (response.Content.Headers.ContentType?.MediaType, response.Content.Headers.ContentDisposition?.DispositionType, response.Headers.GetValues("Content-Security-Policy").Single().Contains("sandbox", StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task A_link_that_pretends_leads_to_a_question()
    {
        var letter = MailServer.Letter("Bank");
        letter.Body = new TextPart("html") { Text = "<a href=\"https://login.evil.example/confirm?a=1&amp;b=2\">https://www.bank.example/&lt;b&gt;</a>" };
        var user = await TestUser.SignInAsync(server, letter);
        using var browser = user.OpenBrowser(server);
        var html = (await browser.GetFromJsonAsync($"api/v1/messages/{await FindIdAsync(browser)}/body", Contract.MessageBody, _token))!.Html;
        var address = System.Text.RegularExpressions.Regex.Match(html, "href=\"(http://localhost:5000/leave[^\"]+)\"").Groups[1].Value;

        // It works without a session as well, and only for links cowlook has sealed.
        using var visitor = TestUser.OpenAnonymousBrowser(server);
        using var page = await visitor.GetAsync(address, _token);
        var text = await page.Content.ReadAsStringAsync(_token);
        Assert.Contains("<strong>login.evil.example</strong>", text, StringComparison.Ordinal);
        Assert.Contains("href=\"https://login.evil.example/confirm?a=1&amp;b=2\"", text, StringComparison.Ordinal);
        Assert.Contains("https://www.bank.example/&lt;b&gt;", text, StringComparison.Ordinal);
        Assert.StartsWith("default-src 'none'", page.Headers.GetValues("Content-Security-Policy").Single(), StringComparison.Ordinal);
        Assert.DoesNotContain("evil", await visitor.GetStringAsync("leave?to=aHR0cHM6Ly9ldmlsLmV4YW1wbGU", _token), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_folder_leaves_as_one_archive_without_what_is_gone_by_then()
    {
        var letters = Enumerable.Range(1, 4).Select(number => MailServer.Letter(number < 3 ? "Same: subject" : $"Letter {number}")).ToArray();
        var user = await TestUser.SignInAsync(server, letters);
        var stranger = await TestUser.SignInAsync(server);
        using var browser = user.OpenBrowser(server);
        using var plain = user.OpenBrowser(server, withApiHeaders: false);
        var inbox = (await browser.GetFromJsonAsync("api/v1/folders", Contract.FolderListResponse, _token))!.Items.Single(folder => folder.Role == "inbox").Id;

        // Somebody has deleted one on the phone, and cowlook has not looked since.
        await server.Mail.ExecuteAsync($"doveadm expunge -u {user.Address} mailbox INBOX HEADER Subject 'Letter 4'");
        using var answer = await plain.GetAsync($"api/v1/folders/{inbox}/export", HttpCompletionOption.ResponseHeadersRead, _token);
        Assert.Equal((HttpStatusCode.OK, "Inbox.zip", null), (answer.StatusCode, answer.Content.Headers.ContentDisposition!.FileNameStar, answer.Content.Headers.ContentLength));
        Assert.Contains("sandbox", Assert.Single(answer.Headers.GetValues("Content-Security-Policy")), StringComparison.Ordinal);
        await using var zip = new ZipArchive(new MemoryStream(await answer.Content.ReadAsByteArrayAsync(_token)), ZipArchiveMode.Read);
        Assert.Equal(["Letter 3.eml", "Same_ subject.eml", "Same_ subject.eml"], zip.Entries.Select(entry => entry.FullName[16..].Replace(" (1)", "", StringComparison.Ordinal)).Order(StringComparer.Ordinal));
        Assert.Equal(3, zip.Entries.Select(entry => entry.FullName).Distinct().Count());
        await using var content = await zip.GetEntry(zip.Entries.Single(entry => entry.FullName.EndsWith("Letter 3.eml", StringComparison.Ordinal)).FullName)!.OpenAsync(_token);
        Assert.Equal((letters[2].MessageId, "Letter 3"), await MimeMessage.LoadAsync(content, _token) is var message ? (message.MessageId, message.Subject) : default);

        using var other = stranger.OpenBrowser(server, withApiHeaders: false);
        using var refused = await other.GetAsync($"api/v1/folders/{inbox}/export", _token);
        Assert.Equal(HttpStatusCode.NotFound, refused.StatusCode);
        using var checker = stranger.OpenBrowser(server);
        using var unknown = await checker.GetAsync($"api/v1/folders/{inbox}/export-check", _token);
        await unknown.AssertProblemAsync(404, ProblemCodes.NotFound);

        // One at a time, and the other person does not have to wait for it.
        var turns = server.Services.GetRequiredService<ExportTurns>();
        Assert.Equal("ready", (await browser.GetFromJsonAsync($"api/v1/folders/{inbox}/export-check", Contract.FolderExportCheck, _token))!.State);
        using (turns.TryTake(user.Scope.PrincipalId))
        {
            Assert.Equal("running", (await browser.GetFromJsonAsync($"api/v1/folders/{inbox}/export-check", Contract.FolderExportCheck, _token))!.State);
            using var second = await plain.GetAsync($"api/v1/folders/{inbox}/export", _token);
            Assert.Equal(HttpStatusCode.TooManyRequests, second.StatusCode);
            Assert.False(turns.IsTaken(stranger.Scope.PrincipalId));
        }

        Assert.NotEmpty(await plain.GetByteArrayAsync($"api/v1/folders/{inbox}/export", _token));
    }

    [Fact]
    public async Task Files_of_somebody_else_do_not_exist_and_other_sites_cannot_ask_for_any()
    {
        var letter = MailServer.Letter("Private");
        letter.Body = new Multipart("mixed") { letter.Body!, Attachment("a.txt", "text/plain", [65]) };
        var (owner, stranger) = (await TestUser.SignInAsync(server, letter), await TestUser.SignInAsync(server));
        using var browser = owner.OpenBrowser(server);
        var id = await FindIdAsync(browser);
        using var other = stranger.OpenBrowser(server);
        using var visitor = TestUser.OpenAnonymousBrowser(server);
        using var refused = await other.GetAsync($"api/v1/messages/{id}/body", _token);
        await refused.AssertProblemAsync(404, ProblemCodes.NotFound);
        foreach (var path in new[] { $"messages/{id}/parts/2", $"messages/{id}/raw", $"messages/{id}/attachments/archive", $"images/parts/{id}/2" })
        {
            using var foreign = await other.GetAsync($"api/v1/{path}", _token);
            Assert.Equal((path, HttpStatusCode.NotFound), (path, foreign.StatusCode));
            using var unknown = await visitor.GetAsync($"api/v1/{path}", _token);
            Assert.Equal((path, HttpStatusCode.Unauthorized), (path, unknown.StatusCode));
            using var request = new HttpRequestMessage(HttpMethod.Get, $"api/v1/{path}");
            using var crossSite = owner.OpenBrowser(server, withApiHeaders: false);
            crossSite.DefaultRequestHeaders.Remove("Sec-Fetch-Site");
            request.Headers.Add("Sec-Fetch-Site", "cross-site");
            using var embedded = await crossSite.SendAsync(request, _token);
            Assert.Equal((path, HttpStatusCode.Forbidden), (path, embedded.StatusCode));
        }

        using var missing = await browser.GetAsync($"api/v1/messages/{id}/parts/99", _token);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    public async Task Pictures_from_the_Internet_wait_for_a_permission_and_come_through_the_proxy()
    {
        await using var internet = await StartInternetAsync();
        var address = internet.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First().Replace("127.0.0.1", "localhost");
        await using var host = server.StartAnother(await server.CreateDatabaseAsync()).WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddSingleton(new RemoteImageClient(["denied.example"], [], IPAddress.IsLoopback))));
        var letter = MailServer.Letter("News");
        letter.Body = new TextPart("html")
        {
            Text = $"<img src=\"{address}/a.png\" width=\"90\" height=\"90\"><img src=\"{address}/page\" width=\"90\" height=\"90\"><img src=\"{address}/loop\" width=\"90\" height=\"90\"><img src=\"{address}/moved\" width=\"90\" height=\"90\">"
        };
        var user = await TestUser.SignInAsync(host, letter);
        using var browser = user.OpenBrowser(host);
        var id = await FindIdAsync(browser);
        var blocked = (await browser.GetFromJsonAsync($"api/v1/messages/{id}/body", Contract.MessageBody, _token))!;
        Assert.Equal((4, false), (blocked.Info.RemoteImages, blocked.Info.AreRemoteImagesShown));
        Assert.DoesNotContain("images/remote", blocked.Html, StringComparison.Ordinal);
        Assert.DoesNotContain(address, blocked.Html, StringComparison.Ordinal);

        var shown = (await browser.GetFromJsonAsync($"api/v1/messages/{id}/body?remote=true", Contract.MessageBody, _token))!;
        Assert.True(shown.Info.AreRemoteImagesShown);
        var proxied = shown.Html.Split("/images/remote/").Skip(1).Select(part => $"api/v1/images/remote/{part.Split('"')[0]}").Distinct().ToArray();
        var answers = new List<HttpStatusCode>();
        foreach (var path in proxied)
        {
            using var response = await browser.GetAsync(path, _token);
            answers.Add(response.StatusCode);
        }

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.OK], answers);

        // An address works for the person it was made for, and cannot be made up.
        using var stranger = (await TestUser.SignInAsync(host)).OpenBrowser(host);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync(proxied[0], _token)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await browser.GetAsync("api/v1/images/remote/made-up", _token)).StatusCode);

        // Whoever writes a text with a picture sees it, through the same proxy.
        using var written = await browser.PostAsJsonAsync("api/v1/texts/actions/show-pictures", new([$"{address}/a.png", "javascript:x()", "/api/v1/session", "file:///etc/passwd"]), Contract.TextPicturesRequest, _token);
        var urls = (await written.Content.ReadFromJsonAsync(Contract.TextPictures, _token))!.Urls;
        Assert.Equal([null, null, null], urls.Skip(1));
        Assert.Equal(HttpStatusCode.OK, (await browser.GetAsync(urls[0]!.TrimStart('/'), _token)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync(urls[0]!.TrimStart('/'), _token)).StatusCode);

        using var trust = await browser.PostAsJsonAsync("api/v1/trusted-senders", new("BEN@example.org"), Contract.TrustedSenderRequest, _token);
        Assert.Equal("ben@example.org", Assert.Single((await trust.Content.ReadFromJsonAsync(Contract.TrustedSenderList, _token))!.Items).Address);
        var trusted = (await browser.GetFromJsonAsync($"api/v1/messages/{id}/body", Contract.MessageBody, _token))!;
        Assert.Equal((true, true), (trusted.Info.IsTrustedSender, trusted.Info.AreRemoteImagesShown));
        using var removed = await browser.DeleteAsync("api/v1/trusted-senders/ben@example.org", _token);
        Assert.Empty((await removed.Content.ReadFromJsonAsync(Contract.TrustedSenderList, _token))!.Items);
        foreach (var person in new[] { "ann@example.org", "ben@example.org" })
        {
            using var added = await browser.PostAsJsonAsync("api/v1/trusted-senders", new(person), Contract.TrustedSenderRequest, _token);
            added.EnsureSuccessStatusCode();
        }

        using var cleared = await browser.DeleteAsync("api/v1/trusted-senders", _token);
        Assert.Equal(HttpStatusCode.NoContent, cleared.StatusCode);
        Assert.Empty((await browser.GetFromJsonAsync("api/v1/trusted-senders", Contract.TrustedSenderList, _token))!.Items);
    }

    [Fact]
    public async Task A_message_says_how_to_leave_the_list_and_whether_its_sender_is_genuine()
    {
        var letter = MailServer.Letter("Offers");
        letter.Headers.Insert(0, "Authentication-Results", "localhost; dkim=none; dmarc=fail (p=reject) header.from=example.org");
        letter.Headers.Add("List-Unsubscribe", "<mailto:leave@example.org?subject=leave%20me>, <https://example.org/leave>");
        var user = await TestUser.SignInAsync(server, letter);
        using var browser = user.OpenBrowser(server);
        var info = (await browser.GetFromJsonAsync($"api/v1/messages/{await FindIdAsync(browser)}/body", Contract.MessageBody, _token))!.Info;
        Assert.Equal((true, new("mail", "leave@example.org", "leave me")), (info.IsForged, info.Unsubscribe));
    }

    [Fact]
    public async Task An_attached_message_opens_with_everything_that_is_in_it()
    {
        var deepest = MailServer.Letter("Deepest", "At the bottom");
        var inner = MailServer.Letter("Übersicht", from: "\"Jörg, Müller\" <joerg@example.org>", to: "Ann <ann@example.org>, team: ben@example.org;");
        inner.Body = new Multipart("mixed")
        {
            new MultipartRelated
            {
                new TextPart("html") { Text = "<p>Inside</p><script>evil()</script><img src=\"cid:logo@example\"><img src=\"https://tracker.example/x.png\">" },
                new MimePart("image", "png") { ContentId = "logo@example", ContentDisposition = new(ContentDisposition.Inline), ContentTransferEncoding = ContentEncoding.Base64, Content = new MimeContent(new MemoryStream(Png)) }
            },
            Attachment("notes.txt", "text/plain", "Hello"u8.ToArray()),
            new MessagePart { Message = deepest }
        };
        using var saved = new MemoryStream();
        await inner.WriteToAsync(saved, _token);
        var letter = MailServer.Letter("Outer");
        letter.Body = new Multipart("mixed") { new TextPart("plain") { Text = "See below" }, new MessagePart { Message = inner }, Attachment("saved.eml", "application/octet-stream", saved.ToArray()), Attachment("fake.eml", "application/octet-stream", [0, 1, 2]) };
        var user = await TestUser.SignInAsync(server, letter);
        using var browser = user.OpenBrowser(server);
        using var plain = user.OpenBrowser(server, withApiHeaders: false);
        var id = await FindIdAsync(browser);
        var files = (await browser.GetFromJsonAsync($"api/v1/messages/{id}/body", Contract.MessageBody, _token))!.Attachments;
        Assert.Equal([true, true, true], files.Select(file => file.IsMessage));

        // Attached as a message, and as a file that somebody has saved before.
        foreach (var file in files.Take(2))
        {
            var message = await OpenAsync(file.PartId);
            Assert.Equal((new("Jörg, Müller", "joerg@example.org"), "Übersicht", new DateTimeOffset(2026, 12, 1, 8, 0, 0, TimeSpan.Zero)), (message.From, message.Subject, message.SentAt));
            Assert.Equal([new("Ann", "ann@example.org"), new(null, "ben@example.org")], message.To);
            Assert.Contains("Inside", message.Html, StringComparison.Ordinal);
            Assert.DoesNotContain("evil", message.Html, StringComparison.Ordinal);
            Assert.Equal((1, false, false), (message.Info.RemoteImages, message.Info.AreRemoteImagesShown, message.Info.IsTrustedSender));
            Assert.True((await OpenAsync(file.PartId, remote: true)).Info.AreRemoteImagesShown);

            var picture = Assert.Single(message.Attachments, attachment => attachment.IsInline);
            Assert.Contains($"/images/parts/{id}/{picture.PartId}", message.Html, StringComparison.Ordinal);
            Assert.Equal(Png, await plain.GetByteArrayAsync($"api/v1/images/parts/{id}/{picture.PartId}", _token));
            var notes = Assert.Single(message.Attachments, attachment => attachment.Name == "notes.txt");
            Assert.Equal("Hello", await plain.GetStringAsync($"api/v1/messages/{id}/parts/{notes.PartId}", _token));
            Assert.Equal("Hello", (await browser.GetFromJsonAsync($"api/v1/messages/{id}/parts/{notes.PartId}/text", Contract.AttachmentText, _token))!.Text);
            var last = await OpenAsync(Assert.Single(message.Attachments, attachment => attachment.IsMessage).PartId);
            Assert.Equal("Deepest", last.Subject);
            Assert.Contains("At the bottom", last.Html, StringComparison.Ordinal);
        }

        // What only has the name of a message is an empty one, and other parts are none.
        Assert.Equal((null, null), ((await OpenAsync(files[2].PartId)).From, (await OpenAsync(files[2].PartId)).Subject));
        foreach (var wrong in new[] { "1", "9", "2~9", "9~1", "2~", "~", string.Join('~', Enumerable.Repeat("2", 40)) })
        {
            using var response = await browser.GetAsync($"api/v1/messages/{id}/parts/{wrong}/message", _token);
            await response.AssertProblemAsync(404, ProblemCodes.NotFound);
        }

        async Task<AttachedMessage> OpenAsync(string partId, bool remote = false) =>
            (await browser.GetFromJsonAsync($"api/v1/messages/{id}/parts/{partId}/message?remote={remote}", Contract.AttachedMessage, _token))!;
    }

    [Fact]
    public async Task The_header_and_attached_text_are_given_as_text()
    {
        var letter = MailServer.Letter("Minutes");
        letter.Headers.Insert(0, "Authentication-Results", "localhost; dkim=pass header.d=example.org; spf=pass; dmarc=pass header.from=example.org");
        letter.Headers.Add("X-Odd", "<script>alert(1)</script>");
        var builder = new BodyBuilder { TextBody = "See the files." };
        builder.Attachments.Add("notes.txt", System.Text.Encoding.UTF8.GetBytes("Größe <b>12</b>\n"), new ContentType("text", "plain"));
        builder.Attachments.Add("long.log", new byte[1100 * 1024].Select(_ => (byte)'x').ToArray(), new ContentType("application", "octet-stream"));
        builder.Attachments.Add("wrong.txt", new byte[] { 0x4d, 0x5a, 0, 1 }, new ContentType("text", "plain"));
        builder.Attachments.Add("setup.exe", new byte[] { 0x4d, 0x5a, 0, 1 }, new ContentType("application", "octet-stream"));
        letter.Body = builder.ToMessageBody();
        var user = await TestUser.SignInAsync(server, letter);
        using var browser = user.OpenBrowser(server);
        var id = await FindIdAsync(browser);
        var headers = (await browser.GetFromJsonAsync($"api/v1/messages/{id}/headers", Contract.MessageHeaders, _token))!;
        Assert.Equal(new("pass", "pass", "pass"), headers.Authentication);
        Assert.Contains("\nX-Odd: <script>alert(1)</script>", headers.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("See the files", headers.Text, StringComparison.Ordinal);

        var files = (await browser.GetFromJsonAsync($"api/v1/messages/{id}/body", Contract.MessageBody, _token))!.Attachments;
        Assert.Equal([true, true, true, false], files.Select(file => file.IsText));
        Assert.Equal(new("Größe <b>12</b>\n", false), await ReadAsync(files[0]));
        var cut = await ReadAsync(files[1]);
        Assert.Equal((1024 * 1024, true), (cut.Text.Length, cut.IsTruncated));
        using var refused = await browser.GetAsync($"api/v1/messages/{id}/parts/{files[2].PartId}/text", _token);
        await refused.AssertProblemAsync(415, ProblemCodes.UnsupportedMediaType);

        async Task<AttachmentText> ReadAsync(AttachmentSummary file) => (await browser.GetFromJsonAsync($"api/v1/messages/{id}/parts/{file.PartId}/text", Contract.AttachmentText, _token))!;
    }

    [Fact]
    public async Task Leaving_a_list_is_one_request_to_exactly_the_address_in_the_message()
    {
        await using var internet = await StartInternetAsync();
        var address = internet.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First().Replace("127.0.0.1", "localhost");
        using var client = new RemoteImageClient(["denied.example"], [], IPAddress.IsLoopback);
        Assert.True(await client.UnsubscribeAsync(new($"{address}/leave"), _token));
        Assert.False(await client.UnsubscribeAsync(new($"{address}/leave-elsewhere"), _token));
        Assert.False(await client.UnsubscribeAsync(new("https://denied.example/leave"), _token));
        using var strict = new RemoteImageClient([], []);
        Assert.False(await strict.UnsubscribeAsync(new($"{address}/leave"), _token));
    }

    [Theory]
    [InlineData("8.8.8.8", true), InlineData("2606:4700::1111", true), InlineData("127.0.0.1", false), InlineData("10.1.2.3", false), InlineData("172.31.0.1", false)]
    [InlineData("192.168.1.1", false), InlineData("169.254.169.254", false), InlineData("100.64.0.1", false), InlineData("0.0.0.0", false), InlineData("255.255.255.255", false)]
    [InlineData("::1", false), InlineData("fe80::1", false), InlineData("fd00::1", false), InlineData("::ffff:10.0.0.1", false), InlineData("64:ff9b::a00:1", false), InlineData("2002:a00:1::", false)]
    public void Only_public_addresses_are_reached(string address, bool isPublic) => Assert.Equal(isPublic, OutboundGuard.IsPublic(IPAddress.Parse(address)));

    private static MimePart Attachment(string name, string type, byte[] content) => new(ContentType.Parse(type))
    {
        FileName = name, ContentDisposition = new(ContentDisposition.Attachment), ContentTransferEncoding = ContentEncoding.Base64,
        Content = new MimeContent(new MemoryStream(content))
    };

    private static async Task<WebApplication> StartInternetAsync()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        var internet = builder.Build();
        internet.MapGet("/a.png", (HttpRequest request) => request.Headers.Cookie.Count == 0 && request.Headers.Referer.Count == 0 ? Results.Bytes(Png, "text/html") : Results.BadRequest());
        internet.MapGet("/page", () => Results.Content("<html>", "image/png"));
        internet.MapGet("/loop", () => Results.Redirect("/loop"));
        internet.MapPost("/leave", async (HttpRequest request) => (await request.ReadFormAsync())["List-Unsubscribe"] == "One-Click" ? Results.Ok() : Results.BadRequest());
        internet.MapPost("/leave-elsewhere", () => Results.Redirect("/leave", preserveMethod: true));
        internet.MapGet("/moved", () => Results.Redirect("/a.png"));
        await internet.StartAsync();
        return internet;
    }

    private async Task<Guid> FindIdAsync(HttpClient browser)
    {
        var folders = await browser.GetFromJsonAsync("api/v1/folders", Contract.FolderListResponse, _token);
        using var response = await browser.PostAsJsonAsync("api/v1/messages/query", new(new([folders!.Items.Single(folder => folder.Role == "inbox").Id])), Contract.MessageQuery, _token);
        return Assert.Single((await response.Content.ReadFromJsonAsync(Contract.MessageWindow, _token))!.Items).Message.Id;
    }
}
