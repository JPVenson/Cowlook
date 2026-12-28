using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Cowlook.Contracts;
using Cowlook.Core.Repositories;
using Cowlook.Persistence;
using Cowlook.Server.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.StaticAssets;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MimeKit;
using Xunit;

namespace Cowlook.Integration.Tests;

/// <summary>The part of the security test plan that looks at the whole server (architecture/10, section 14.1).</summary>
public sealed partial class SecurityTests(CowlookServer server)
{
    private const string Closed = "default-src 'none'; frame-ancestors 'none'; sandbox";
    private static readonly byte[] Png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_report_about_the_content_policy_says_where_and_nothing_about_the_message()
    {
        using var log = new LogRecorder();
        await using var host = server.StartAnother(await server.CreateDatabaseAsync()).WithWebHostBuilder(web => web.ConfigureServices(services => services.AddSingleton<ILoggerProvider>(log)));
        using var browser = TestUser.OpenAnonymousBrowser(host);
        browser.DefaultRequestHeaders.Remove("Sec-Fetch-Site");
        Assert.Equal(HttpStatusCode.NoContent, await SendAsync("""{"document-uri":"https://mail.example/mail/inbox?q=canary-search","effective-directive":"img-src","blocked-uri":"https://pictures.example/canary-path?canary=1","source-file":"https://mail.example/app.js?canary","line-number":12,"status-code":200}"""));
        Assert.Equal(HttpStatusCode.NoContent, await SendAsync("""{"document-uri":"about","violated-directive":"img-src 'self'","blocked-uri":"https://canary.example/canary"}"""));
        Assert.Equal(HttpStatusCode.NoContent, await SendAsync("""{"document-uri":"https://mail.example/mail","effective-directive":"script-src\r\nnext","blocked-uri":"inline"}"""));
        Assert.Equal(HttpStatusCode.NoContent, await SendAsync("""{"document-uri":"https://mail.example/mail","effective-directive":"style-src","blocked-uri":"inline","source-file":"moz-extension://canary/a.js"}"""));
        Assert.Equal(HttpStatusCode.BadRequest, await SendAsync("[]"));
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, await SendAsync("{}", type: "text/plain"));
        Assert.Equal(HttpStatusCode.Forbidden, await SendAsync("{}", site: "cross-site"));
        Assert.Equal(HttpStatusCode.NoContent, await SendAsync("{}", destination: "empty"));
        Assert.Equal(HttpStatusCode.Forbidden, await SendAsync("{}", destination: "document"));

        var lines = log.Lines.Where(line => line.Category.EndsWith("ContentPolicyLog", StringComparison.Ordinal)).ToList();
        Assert.Equal([LogLevel.Warning, LogLevel.Error, LogLevel.Warning], lines.Select(line => line.Level));
        Assert.StartsWith("The content policy stopped img-src for https://pictures.example at /mail/inbox, from /app.js line 12.", lines[0].Text, StringComparison.Ordinal);
        Assert.Contains("stopped img-src for an address of the kind https.", lines[1].Text, StringComparison.Ordinal);
        Assert.StartsWith("The content policy stopped script-srcnext for inline at /mail,", lines[2].Text, StringComparison.Ordinal);
        Assert.DoesNotContain(lines, line => line.Text.Contains("canary", StringComparison.Ordinal));

        async Task<HttpStatusCode> SendAsync(string report, string type = "application/csp-report", string site = "same-origin", string destination = "report")
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "reports/csp") { Content = new StringContent($$"""{"csp-report":{{report}}}""", new MediaTypeHeaderValue(type)) };
            request.Headers.Add("Sec-Fetch-Site", site);
            request.Headers.Add("Sec-Fetch-Dest", destination);
            using var response = await browser.SendAsync(request, _token);
            return response.StatusCode;
        }
    }

    [Fact]
    public async Task Every_kind_of_answer_has_its_headers()
    {
        var letter = MailServer.Letter("Files");
        letter.Body = new Multipart("mixed") { letter.Body!, Attachment("a.txt", [65]), Attachment("a.png", Png) };
        var user = await TestUser.SignInAsync(server, letter);
        using var browser = user.OpenBrowser(server);
        using var visitor = TestUser.OpenAnonymousBrowser(server);
        var id = await server.Services.InScopeAsync(user.Scope, services => services.GetRequiredService<CowlookDbContext>().Messages.Select(row => row.Id).SingleAsync(_token));
        var parts = (await browser.GetFromJsonAsync($"api/v1/messages/{id}/body", CowlookJsonContext.Default.MessageBody, _token))!.Attachments;
        var picture = $"api/v1/images/parts/{id}/{parts.Single(part => part.Name == "a.png").PartId}";

        // The pages.
        var shell = await ReadAsync(browser, "mail", HttpStatusCode.OK);
        Assert.Matches("^default-src 'none'; script-src 'self' 'wasm-unsafe-eval' 'nonce-[A-Za-z0-9+/=]{32}'; style-src 'self' 'unsafe-inline'; .*form-action 'none'; frame-ancestors 'none'; object-src 'none'; report-uri /reports/csp;$",
            shell["Content-Security-Policy"]);
        var login = await ReadAsync(visitor, "login", HttpStatusCode.OK);
        Assert.Matches("^default-src 'none'; style-src 'self'; img-src 'self'; script-src 'self'; form-action 'self' [^;]+; base-uri 'none'; frame-ancestors 'none'$", login["Content-Security-Policy"]);
        foreach (var page in new[] { shell, login, await ReadAsync(visitor, "signed-out", HttpStatusCode.OK), await ReadAsync(visitor, "mail", HttpStatusCode.Redirect) })
        {
            Assert.Equal("same-origin", page["Cross-Origin-Opener-Policy"]);
            Assert.Contains("camera=()", page["Permissions-Policy"], StringComparison.Ordinal);
            AssertPrivate(page);
        }

        // Files of strangers: downloads are never kept, pictures inside of a message for a day by this browser alone.
        foreach (var path in new[] { $"api/v1/messages/{id}/parts/{parts[0].PartId}", $"api/v1/messages/{id}/raw", $"api/v1/messages/{id}/attachments/archive" })
        {
            var file = await ReadAsync(browser, path, HttpStatusCode.OK);
            AssertClosed(file);
            Assert.Equal(("no-store", "application/octet-stream"), (file["Cache-Control"], file["Content-Type"]));
            Assert.StartsWith("attachment", file["Content-Disposition"], StringComparison.Ordinal);
        }

        var image = await ReadAsync(browser, picture, HttpStatusCode.OK);
        AssertClosed(image);
        Assert.Matches("private", image["Cache-Control"]);

        // Every address of the server, whether it exists for this person or not, and some that do not exist at all.
        var endpoints = server.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>().ToArray();
        var routes = endpoints.Where(endpoint => endpoint.Metadata.GetMetadata<StaticAssetDescriptor>() is null
                && endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods is null or [] or [.., "GET"])
            .Select(endpoint => Parameter().Replace(endpoint.RoutePattern.RawText!.TrimStart('/'), match => match.Value.Contains("guid", StringComparison.Ordinal) ? $"{Guid.NewGuid()}" : "x")).Distinct().ToArray();
        Assert.True(routes.Length > 35, string.Join('\n', routes));
        foreach (var path in routes.Concat(["nothing", "nothing.php", ".env", "auth/nothing", "api", "api/v1/nothing", "api/v2/session", "status", "_framework/nothing.js"]))
        {
            foreach (var caller in new[] { browser, visitor })
            {
                using var response = await caller.GetAsync(path, HttpCompletionOption.ResponseHeadersRead, _token);
                Assert.True((int)response.StatusCode < 500, $"{path} gave {response.StatusCode}");
                var headers = HeadersOf(response);
                AssertCommon(headers, path);
                Assert.True(headers.ContainsKey("Content-Security-Policy") && headers["X-Frame-Options"] == "DENY" && headers["X-Robots-Tag"] == "noindex, nofollow", path);


                // The list of the program's own files is one of these files, although it has no such mark.
                Assert.True(path.StartsWith("api/v1/images", StringComparison.Ordinal) || path.StartsWith("_framework/resource-collection", StringComparison.Ordinal)
                    || headers["Cache-Control"].Contains("no-store", StringComparison.Ordinal), path);
                Assert.False(response.Content.Headers.ContentType?.MediaType == "text/html" && path.StartsWith("api", StringComparison.Ordinal), path);
            }
        }

        foreach (var method in new[] { "OPTIONS", "TRACE", "PUT", "PROPFIND" })
        {
            using var request = new HttpRequestMessage(new(method), "api/v1/session");
            using var refused = await visitor.SendAsync(request, _token);
            Assert.False(refused.IsSuccessStatusCode, method);
            Assert.DoesNotContain(refused.Headers, header => header.Key.StartsWith("Access-Control", StringComparison.OrdinalIgnoreCase));
            AssertPrivate(HeadersOf(refused));
        }

        // The program itself may be kept by the browser. It is the same for everybody.
        var asset = await ReadAsync(visitor, endpoints.First(endpoint => endpoint.RoutePattern.RawText!.EndsWith("app.css", StringComparison.Ordinal)).RoutePattern.RawText!, HttpStatusCode.OK);
        AssertCommon(asset, "app.css");
        Assert.DoesNotContain("Content-Security-Policy", asset.Keys);
        Assert.DoesNotContain("no-store", asset.GetValueOrDefault("Cache-Control", ""), StringComparison.Ordinal);
    }

    [Fact]
    public async Task No_secret_and_no_word_of_the_mail_reaches_the_log_the_answers_or_the_store()
    {
        using var log = new LogRecorder();
        var database = await server.CreateDatabaseAsync();
        var address = $"{Guid.NewGuid():N}@example.test";
        await using var host = server.StartAnother(database, null, ("Logging:LogLevel:Cowlook", "Trace"), ("Cowlook:Diagnostics:ProtocolTrace:Accounts:0", address.ToUpperInvariant()))
            .WithWebHostBuilder(builder => builder.ConfigureTestServices(services => services.AddSingleton<ILoggerProvider>(log)));
        var letter = MailServer.Letter("canary-subject", "canary-text https://canary-link.example/?canary-query", "canary-name <canary-sender@example.org>");
        letter.Body = new Multipart("mixed") { new TextPart("html") { Text = "<p>canary-text</p><img src=\"https://canary-picture.example/a.png?canary-query\" width=90 height=90>" }, Attachment("canary-file.txt", [65]) };
        await server.Mail.DeliverAsync(address, "INBOX", letter);

        // Somebody mistypes the password and then gets in.
        using var browser = TestUser.OpenAnonymousBrowser(host);
        var form = new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = await ApiProtectionTests.ReadTokenAsync(browser), ["address"] = address, ["password"] = "canary-mistyped"
        };
        using var wrong = await browser.PostAsync("auth/dev-sign-in", new FormUrlEncodedContent(form), _token);
        form["password"] = MailServer.Password;
        using var entered = await browser.PostAsync("auth/dev-sign-in", new FormUrlEncodedContent(form), _token);
        var cookie = entered.Headers.GetValues("Set-Cookie").Single(value => value.StartsWith(SessionCookie.InsecureName, StringComparison.Ordinal)).Split(';')[0].Split('=', 2)[1];
        var answers = new StringBuilder(await browser.GetStringAsync("mail", _token));
        browser.DefaultRequestHeaders.Add(ApiHeaders.Client, "tests");
        var bootstrap = await browser.GetStringAsync("api/v1/bootstrap", _token);
        answers.Append(bootstrap);
        var session = JsonElement.Parse(bootstrap).GetProperty("session");
        browser.DefaultRequestHeaders.Add(ApiHeaders.Principal, session.GetProperty("principal").GetProperty("id").GetString());

        // They read, look for something and answer.
        Guid inbox = default, message = default;
        for (var attempt = 0; attempt < 100 && message == default; attempt++)
        {
            var folders = (await browser.GetFromJsonAsync("api/v1/folders", CowlookJsonContext.Default.FolderListResponse, _token))!.Items;
            inbox = folders.FirstOrDefault(folder => folder.Role == "inbox")?.Id ?? default;
            message = inbox == default ? default : (await QueryAsync(null)).Items is [var first, ..] ? first.Message.Id : default;
            await Task.Delay(100, _token);
        }

        Assert.NotEqual(default, message);
        Assert.Single((await QueryAsync("canary-subject")).Items);
        var body = (await browser.GetFromJsonAsync($"api/v1/messages/{message}/body?remote=true", CowlookJsonContext.Default.MessageBody, _token))!;
        await browser.GetByteArrayAsync($"api/v1/messages/{message}/parts/{body.Attachments[0].PartId}", _token);
        using var picture = await browser.GetAsync($"api/v1/images/remote/{body.Html!.Split("/images/remote/")[1].Split('"')[0]}", _token);
        Assert.Equal(HttpStatusCode.NotFound, picture.StatusCode); // There is no such host.
        await SendAsync("canary-recipient@example.org", SendStates.Done);
        await SendAsync("canary-refused@nobody.test", SendStates.Failed);
        await SendAsync("canary-delayed@busy.test", SendStates.Waiting);
        await SendAsync("canary-lost@broken.test", SendStates.Unknown);
        await SendAsync("canary-recipient@example.org", SendStates.Failed, from: "other-sender@denied.test");

        // A report of the browser with something in it that does not belong there, and requests that fail.
        using var report = await browser.PostAsJsonAsync("api/v1/diagnostics/client-errors",
            new ClientErrorReport("/mail?q=canary-search", "TypeError\r\n{\"Level\":\"Error\"}", "abc"), CowlookJsonContext.Default.ClientErrorReport, _token);
        Assert.Equal(HttpStatusCode.NoContent, report.StatusCode);
        foreach (var path in new[] { "api/v1/drafts/canary-id", $"api/v1/messages/{Guid.NewGuid()}/body?canary-query=1", "api/v1/folders?accountId=canary-id" })
        {
            using var failed = await browser.GetAsync(path, _token);
            answers.Append(await failed.Content.ReadAsStringAsync(_token));
        }

        var account = (await browser.GetFromJsonAsync("api/v1/folders", CowlookJsonContext.Default.FolderListResponse, _token))!.Items[0].AccountId;
        using var rules = await browser.GetAsync($"api/v1/accounts/{account}/rules", _token);
        Assert.Equal(HttpStatusCode.OK, rules.StatusCode);
        await browser.PostAsync("api/v1/sessions/actions/end-all", null, _token);
        await host.DisposeAsync();

        // The shipped levels apply to the framework. Below them it writes addresses of requests, as an operator can choose to.
        var written = log.Lines.Where(line => line.Category.StartsWith("Cowlook", StringComparison.Ordinal)
            || line.Level >= (line.Category.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal) || line.Category.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal)
                ? LogLevel.Warning : LogLevel.Information)).ToArray();
        Assert.True(written.Length > 10);
        Assert.Contains(written, line => line.Category == "Cowlook.Client" && line.Text.Contains("TypeError", StringComparison.Ordinal) && !line.Text.Contains('\n', StringComparison.Ordinal));
        Assert.Contains(written, line => line.Category == "Cowlook.Audit" && line.Text.Contains("session.signed-in", StringComparison.Ordinal));
        Assert.Contains(written, line => line.Category == "Cowlook.Audit" && line.Text.Contains("send.denied", StringComparison.Ordinal) && line.Text.Contains("other-sender@denied.test", StringComparison.Ordinal));
        string[] secrets = [MailServer.Password, "canary-mistyped", cookie, Convert.ToBase64String(Encoding.UTF8.GetBytes($"\0{address}\0{MailServer.Password}"))];

        // The protocol of a mailbox names its folders and the people it writes to, but nothing of what is in a message.
        var trace = await File.ReadAllTextAsync(Assert.Single(Directory.GetFiles(Path.Combine(server.DirectoryOf(database), "data", "traces"))), _token);
        Assert.All([" imap#", " smtp#", " dav#", " sieve#", " AUTHENTICATE ***", "SELECT INBOX", "UID SEARCH … (", " FETCH … (", "MAIL FROM:<", "(the message, ", "PROPFIND "],
            part => Assert.Contains(part, trace, StringComparison.Ordinal));
        Assert.All(secrets.Concat(["canary-subject", "canary-text", "canary-name", "canary-sender", "canary-link", "canary-picture", "canary-file", "canary-search"]),
            canary => Assert.DoesNotContain(canary, trace, StringComparison.Ordinal));
        foreach (var canary in secrets.Append("canary"))
        {
            Assert.DoesNotContain(written, line => line.Text.Contains(canary, StringComparison.OrdinalIgnoreCase));
        }

        Assert.All(secrets, secret => Assert.DoesNotContain(secret, answers.ToString(), StringComparison.Ordinal));

        // What somebody finds who gets hold of the database.
        var dump = await server.Postgres.ExecAsync(["pg_dump", "--username=postgres", "--data-only", "--inserts", database], _token);
        Assert.Contains(address, dump.Stdout, StringComparison.Ordinal);
        Assert.All(secrets, secret => Assert.DoesNotContain(secret, dump.Stdout, StringComparison.Ordinal));
        var audit = dump.Stdout.Split('\n').Where(line => line.StartsWith("INSERT INTO audit.", StringComparison.Ordinal)).ToArray();
        Assert.NotEmpty(audit);
        Assert.DoesNotContain(audit, line => line.Contains("canary", StringComparison.Ordinal) && !line.Contains("canary-sender@denied.test", StringComparison.Ordinal));

        async Task<MessageWindow> QueryAsync(string? text)
        {
            using var response = await browser.PostAsJsonAsync("api/v1/messages/query",
                new MessageQuery(new([inbox]), text is null ? null : new MessageFilter(Text: text)), CowlookJsonContext.Default.MessageQuery, _token);
            return (await response.Content.ReadFromJsonAsync(CowlookJsonContext.Default.MessageWindow, _token))!;
        }

        async Task SendAsync(string to, string state, string? from = null)
        {
            using var created = await browser.PostAsJsonAsync("api/v1/drafts", new("reply", message), CowlookJsonContext.Default.DraftSeed, _token);
            Assert.True(created.IsSuccessStatusCode, string.Join('\n', log.Lines.Where(line => line.Level >= LogLevel.Error).Select(line => line.Text)));
            var draft = (await created.Content.ReadFromJsonAsync(CowlookJsonContext.Default.Draft, _token))!;
            using var file = new ByteArrayContent([1]) { Headers = { ContentType = new("text/plain") } };
            using var uploaded = await browser.PostAsync($"api/v1/drafts/{draft.Id}/attachments?name=canary-upload.txt&inline=false", file, _token);
            uploaded.EnsureSuccessStatusCode();
            using var saved = await browser.PutAsJsonAsync($"api/v1/drafts/{draft.Id}",
                new(new("canary-name", from ?? address), [new("canary-name", to)], [], [new(null, "canary-hidden@example.org")], "canary-subject", "<p>canary-text</p>"),
                CowlookJsonContext.Default.DraftContent, _token);
            draft = (await saved.Content.ReadFromJsonAsync(CowlookJsonContext.Default.Draft, _token))!;
            using var sent = await browser.PostAsJsonAsync($"api/v1/drafts/{draft.Id}/actions/send", new(draft.Etag, 0), CowlookJsonContext.Default.SendRequest, _token);
            Assert.True(sent.IsSuccessStatusCode, await sent.Content.ReadAsStringAsync(_token));
            var id = (await sent.Content.ReadFromJsonAsync(CowlookJsonContext.Default.OutboxItem, _token))!.Id;
            var item = "";
            for (var attempt = 0; attempt < 100 && item != state; attempt++)
            {
                await Task.Delay(100, _token);
                item = (await browser.GetFromJsonAsync("api/v1/outbox", CowlookJsonContext.Default.OutboxList, _token))!.Items.Single(item => item.Id == id).State;
            }

            Assert.Equal((to, state), (to, item));
        }
    }

    [Fact]
    public async Task No_message_stops_the_reading_of_a_mailbox()
    {
        const string Emoji = "\U0001F600";
        string[] headers =
        [
            $"Subject: {new string('a', 999)}{Emoji}{Emoji}", "Subject: =?utf-16?b?2D0=?=", "Subject: =?utf-8?b?7aC9?= =?x-unknown?q?=00=01?=", "Subject:", "Subject: a\uFFFEb", $"References: {string.Concat(Enumerable.Repeat("<a@b> ", 400))}",
            "References: <\u0001@\u0002> <=?utf-8?b?AA==?=> <<<>>>", "From: =?utf-8?b?AAAA?= <\u0001\u0002@x>", "From: @@@,,,;;;<<<", "X-Cowlook-Draft: =?utf-16?b?2D0=?=", "Message-ID: <>",
            "Date: Thu, 99 Foo 99999 99:99:99 +9999", "Date: Sat, 01 Jan 0001 00:00:00 +1400", "X-Priority: \u0001", $"To: {string.Join(", ", Enumerable.Range(0, 2000).Select(number => $"p{number}@x.test"))}",
            $"Content-Type: multipart/mixed; boundary=\"{new string('b', 70)}\"", "Content-Type: text/calendar; method=\"=?utf-16?b?2D0=?=\"", "Content-Type: message/rfc822"
        ];
        string[] bodies = [$"{new string('a', 254)}{Emoji}{new string('b', 40)}", string.Concat(Enumerable.Repeat(Emoji, 400)), "", "\u0001\u0002\u007F", new string('\u0301', 3000)];
        var letters = headers.SelectMany(header => bodies.Select(body => $"{header}\r\nContent-Transfer-Encoding: 8bit\r\n{(header.StartsWith("Content-Type", StringComparison.Ordinal) ? "" : "Content-Type: text/plain; charset=utf-8\r\n")}\r\n{body}"))
            .Select(raw => MimeMessage.Load(new MemoryStream(Encoding.UTF8.GetBytes(raw)), _token)).ToArray();
        var user = await TestUser.SignInAsync(server, letters);
        using var browser = user.OpenBrowser(server);
        var ids = await server.Services.InScopeAsync(user.Scope, services => services.GetRequiredService<CowlookDbContext>().Messages.Select(row => row.Id).ToArrayAsync(_token));
        Assert.Equal(letters.Length, ids.Length);
        foreach (var id in ids)
        {
            using var response = await browser.GetAsync($"api/v1/messages/{id}/body", _token);
            Assert.True(response.IsSuccessStatusCode, $"{response.StatusCode} {await response.Content.ReadAsStringAsync(_token)}");
        }
    }

    private static void AssertCommon(Dictionary<string, string> headers, string path) => Assert.Equal((path, "nosniff", "same-origin", true, false),
        (path, headers["X-Content-Type-Options"], headers["Cross-Origin-Resource-Policy"], headers["Referrer-Policy"] is "no-referrer" or "same-origin", headers.ContainsKey("Server")));

    private static void AssertPrivate(Dictionary<string, string> headers)
    {
        AssertCommon(headers, "");
        Assert.Contains("no-store", headers["Cache-Control"], StringComparison.Ordinal);
        Assert.Equal(("DENY", "noindex, nofollow"), (headers["X-Frame-Options"], headers["X-Robots-Tag"]));
    }

    private static void AssertClosed(Dictionary<string, string> headers)
    {
        AssertCommon(headers, "");
        Assert.Equal((Closed, "DENY"), (headers["Content-Security-Policy"], headers["X-Frame-Options"]));
    }

    private async Task<Dictionary<string, string>> ReadAsync(HttpClient browser, string path, HttpStatusCode status)
    {
        using var response = await browser.GetAsync(path, _token);
        Assert.Equal((path, status), (path, response.StatusCode));
        return HeadersOf(response);
    }

    private static Dictionary<string, string> HeadersOf(HttpResponseMessage response) => response.Headers.Concat(response.Content.Headers)
        .ToDictionary(header => header.Key, header => string.Join(", ", header.Value), StringComparer.OrdinalIgnoreCase);

    private static MimePart Attachment(string name, byte[] content) => new("application", "octet-stream")
    {
        FileName = name, ContentDisposition = new(ContentDisposition.Attachment), ContentTransferEncoding = ContentEncoding.Base64, Content = new MimeContent(new MemoryStream(content))
    };

    [GeneratedRegex(@"\{[^}]*\}")]
    private static partial Regex Parameter();
}
