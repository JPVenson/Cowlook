using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Serialization.Metadata;
using Cowlook.Contracts;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Cowlook.Server.Services.Compose;
using Microsoft.Extensions.DependencyInjection;
using MimeKit;
using Xunit;
using static Cowlook.Integration.Tests.ComposeCalls;

namespace Cowlook.Integration.Tests;

/// <summary>Writing and sending over the API, against a real mailbox and a submission server that misbehaves on demand.</summary>
public sealed class ComposeTests(CowlookServer server)
{
    private static readonly byte[] Picture = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;

    [Fact]
    public async Task What_somebody_writes_as_html_is_shown_as_it_would_leave()
    {
        var user = await TestUser.SignInAsync(server);
        using var browser = user.OpenBrowser(server);
        var draft = await CreateAsync(browser, new("new"));
        var picture = await UploadAsync(browser, draft.Id, "logo.png", "image/png", Picture, inline: true);
        var html = $"<style>p {{ color: red }}</style><p onclick=\"x()\">Hi</p><img src=\"{picture.Url}\"><script>x()</script>";
        var clean = await AskAsync(new(html, draft.Id));
        Assert.Equal(["<script>", "onclick"], clean.Removed.Order(StringComparer.Ordinal));
        Assert.Equal($"<p style=\"color: rgba(255, 0, 0, 1);\">Hi</p><img src=\"{picture.Url}\">", clean.Html);

        // The picture belongs to the message, so a signature cannot show it.
        Assert.DoesNotContain("/images/", (await AskAsync(new(html))).Html, StringComparison.Ordinal);
        Assert.Empty((await AskAsync(new("<p>Kind regards</p>"))).Removed);
        Assert.Equal(draft.Html, (await browser.GetFromJsonAsync($"api/v1/drafts/{draft.Id}", CowlookJsonContext.Default.Draft, _token))!.Html);

        async Task<CleanedText> AskAsync(TextCleanRequest request)
        {
            using var response = await browser.PostAsJsonAsync("api/v1/texts/actions/clean", request, CowlookJsonContext.Default.TextCleanRequest, _token);
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(_token));
            return (await response.Content.ReadFromJsonAsync(CowlookJsonContext.Default.CleanedText, _token))!;
        }
    }

    [Fact]
    public async Task An_answer_to_a_message_nobody_could_edit_still_has_its_words()
    {
        var letter = MailServer.Letter("Deep");
        letter.Body = new MimeKit.TextPart("html") { Text = string.Concat(Enumerable.Repeat("<div>", 300)) + "The words" };
        var user = await TestUser.SignInAsync(server, letter);
        using var browser = user.OpenBrowser(server);
        var draft = await CreateAsync(browser, new("reply", (await FindFirstAsync(browser, "inbox")).Id));
        Assert.Contains("The words", draft.Html, StringComparison.Ordinal);
    }

    /// <summary>It was stored empty once, and would have left like that.</summary>
    [Fact]
    public async Task A_text_that_cannot_be_cleaned_is_refused_and_what_was_there_stays()
    {
        var user = await TestUser.SignInAsync(server);
        using var browser = user.OpenBrowser(server);
        var draft = await CreateAsync(browser, new("new"));
        var content = new DraftContent(draft.From, [new("Ann", "ann@example.org")], [], [], "Deep", "<p>Before</p>");
        draft = await SaveAsync(browser, draft, content);
        var tooDeep = string.Concat(Enumerable.Repeat("<div>", 300)) + "After";
        using var refused = await browser.PutAsJsonAsync($"api/v1/drafts/{draft.Id}", content with { Html = tooDeep }, CowlookJsonContext.Default.DraftContent, _token);
        await refused.AssertProblemAsync(422, ProblemCodes.TextRefused);
        foreach (var html in new[] { tooDeep, new string('x', DraftContent.MaxHtmlLength + 1) })
        {
            using var check = await browser.PostAsJsonAsync("api/v1/texts/actions/clean", new(html), CowlookJsonContext.Default.TextCleanRequest, _token);
            await check.AssertProblemAsync(422, ProblemCodes.TextRefused);
        }

        Assert.Equal("<p>Before</p>", (await browser.GetFromJsonAsync($"api/v1/drafts/{draft.Id}", CowlookJsonContext.Default.Draft, _token))!.Html);
        using var signature = await browser.PutAsJsonAsync("api/v1/signatures", new(null, draft.AccountId, "Deep", tooDeep),
            CowlookJsonContext.Default.SignatureRequest, _token);
        await signature.AssertProblemAsync(422, ProblemCodes.TextRefused);
    }

    [Fact]
    public async Task A_message_leaves_with_everything_and_its_copy_names_the_hidden_recipients()
    {
        var user = await TestUser.SignInAsync(server);
        using var browser = user.OpenBrowser(server);
        var draft = await CreateAsync(browser, new("new"));
        Assert.Equal((user.Address, "new", "\"1\""), (draft.From.Address, draft.Mode, draft.Etag));
        var picture = await UploadAsync(browser, draft.Id, "logo.png", "image/png", Picture, inline: true);
        var file = await UploadAsync(browser, draft.Id, "Bericht für März.txt", "text/plain", "Hello"u8.ToArray());
        Assert.Equal((true, false, 5), (picture.IsInline, file.IsInline, file.Size));
        Assert.Equal(Picture, await browser.GetByteArrayAsync(picture.Url!.TrimStart('/'), _token));

        draft = await SaveAsync(browser, draft, new(new("Zoë", user.Address), [new("Ann", "ann@example.org")], [], [new(null, "hidden@example.org")], "Grüße",
            $"<p>Hello <b>Ann</b><img src=\"{picture.Url}\" onerror=\"alert(1)\"><script>alert(2)</script></p>"));
        Assert.Equal(2, draft.Attachments.Count);
        Assert.Contains(picture.Url, draft.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("alert", draft.Html, StringComparison.Ordinal);

        var item = await SendAsync(browser, draft);
        Assert.Equal(["ann@example.org", "hidden@example.org"], item.Recipients);
        item = await WaitAsync(browser, item.Id, SendStates.Done);
        Assert.Empty(item.Warnings);

        var (userName, from, recipients, data) = Assert.Single(server.Submission.Received, message => message.From == user.Address);
        Assert.Equal((user.Address, user.Address), (userName, from));
        Assert.Equal(["ann@example.org", "hidden@example.org"], recipients);
        Assert.DoesNotContain("hidden@example.org", data, StringComparison.Ordinal);
        var message = await MimeMessage.LoadAsync(new MemoryStream(Encoding.Latin1.GetBytes(data)), _token);
        Assert.Equal(("Grüße", "Zoë"), (message.Subject, message.From.Mailboxes.Single().Name));
        Assert.Contains("Hello", message.TextBody, StringComparison.Ordinal);
        Assert.Equal("Bericht für März.txt", Assert.Single(message.Attachments).ContentDisposition!.FileName);
        Assert.Contains("cid:", message.HtmlBody, StringComparison.Ordinal);

        // The draft is gone and the message is in Sent, where the person sees whom they wrote to.
        await Assert.ThrowsAsync<HttpRequestException>(() => browser.GetStringAsync($"api/v1/drafts/{draft.Id}", _token));
        using var other = await server.Mail.OpenAsync(user.Address);
        var sent = await other.GetFolderAsync("Sent", _token);
        await sent.OpenAsync(MailKit.FolderAccess.ReadOnly, _token);
        var copy = await sent.GetMessageAsync(0, _token);
        Assert.Equal((message.MessageId, "hidden@example.org"), (copy.MessageId, copy.Bcc.Mailboxes.Single().Address));
        Assert.Contains((await GetAsync(browser, "people?q=ann", CowlookJsonContext.Default.PeopleList)).Items, person => person == new MailAddress("Ann", "ann@example.org"));
    }

    [Fact]
    public async Task Messages_go_along_as_files_just_as_they_came()
    {
        var letters = new[] { MailServer.Letter("Größe: alt/neu"), MailServer.Letter("Größe: alt/neu"), MailServer.Letter("Third") };
        var user = await TestUser.SignInAsync(server, letters);
        using var browser = user.OpenBrowser(server);
        var ids = (await ListInboxAsync(browser)).OrderBy(message => message.Subject).ToList();
        var draft = await CreateAsync(browser, new("new", AttachedMessageIds: [ids[0].Id, ids[1].Id, ids[0].Id]));
        Assert.Equal(("new", "", 2), (draft.Mode, draft.Subject, draft.Attachments.Count));
        Assert.Equal(["Größe_ alt_neu.eml", "Größe_ alt_neu (1).eml"], draft.Attachments.Select(file => file.Name));
        Assert.All(draft.Attachments, file => Assert.True(file.Size > 0));

        draft = await SaveAsync(browser, draft, ContentOf(draft) with { To = [new(null, "ann@example.org")] });
        await WaitAsync(browser, (await SendAsync(browser, draft)).Id, SendStates.Done);
        var data = Assert.Single(server.Submission.Received, message => message.From == user.Address).Data;
        var message = await MimeMessage.LoadAsync(new MemoryStream(Encoding.Latin1.GetBytes(data)), _token);
        var (sent, originals) = (new HashSet<string>(), new HashSet<string>());
        foreach (var (part, id) in message.Attachments.Cast<MimePart>().Zip(ids))
        {
            using var content = new MemoryStream();
            await part.Content!.DecodeToAsync(content, _token);
            sent.Add(Convert.ToBase64String(content.ToArray()));
            originals.Add(Convert.ToBase64String(await browser.GetByteArrayAsync($"api/v1/messages/{id.Id}/raw", _token)));
        }

        Assert.Equal(2, sent.Count);
        Assert.Equal(originals, sent);

        // Both count as forwarded, for other programs as well.
        await user.SynchronizeAsync(server);
        Assert.Equal([true, true, false], (await ListInboxAsync(browser)).OrderBy(entry => entry.Subject).Select(entry => entry.IsForwarded));

        Assert.Equal("FW: Third", (await CreateAsync(browser, new("new", AttachedMessageIds: [ids[2].Id]))).Subject);
        var stranger = await TestUser.SignInAsync(server);
        using var other = stranger.OpenBrowser(server);
        using var refused = await other.PostAsJsonAsync("api/v1/drafts", new("new", AttachedMessageIds: [ids[2].Id]), CowlookJsonContext.Default.DraftSeed, _token);
        await refused.AssertProblemAsync(404, ProblemCodes.NotFound);

        async Task<IReadOnlyList<MessageSummary>> ListInboxAsync(HttpClient reader)
        {
            var inbox = (await GetAsync(reader, "folders", CowlookJsonContext.Default.FolderListResponse)).Items.Single(folder => folder.Role == "inbox").Id;
            using var response = await reader.PostAsJsonAsync("api/v1/messages/query", new(new([inbox])), CowlookJsonContext.Default.MessageQuery, _token);
            return [.. (await response.Content.ReadFromJsonAsync(CowlookJsonContext.Default.MessageWindow, _token))!.Items.Select(row => row.Message)];
        }
    }

    [Fact]
    public async Task Somebody_writes_in_the_letters_they_have_chosen()
    {
        var user = await TestUser.SignInAsync(server, MailServer.Letter("Plan"));
        using var browser = user.OpenBrowser(server);
        Assert.StartsWith("<div><br></div>", (await CreateAsync(browser, new("new"))).Html, StringComparison.Ordinal);
        using var chosen = await browser.PatchAsync("api/v1/settings", new StringContent("""{"mail":{"compose":{"font":"serif","fontSize":14}}}""", System.Text.Encoding.UTF8, "application/json"), _token);
        Assert.True(chosen.IsSuccessStatusCode, await chosen.Content.ReadAsStringAsync(_token));
        foreach (var seed in new DraftSeed[] { new("new"), new("reply", (await FindFirstAsync(browser, "inbox")).Id) })
        {
            var html = (await CreateAsync(browser, seed)).Html;
            Assert.Matches("^<div style=\"font-family: ?Georgia, [^\"]*; ?font-size: ?14pt", html);
        }

        Assert.DoesNotContain("Georgia", (await CreateAsync(browser, new("new", IsPlainText: true))).Html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_message_in_plain_text_has_no_second_version_with_formatting()
    {
        var user = await TestUser.SignInAsync(server);
        using var browser = user.OpenBrowser(server);
        var draft = await CreateAsync(browser, new("new", IsPlainText: true));
        Assert.True(draft.IsPlainText);
        var picture = await UploadAsync(browser, draft.Id, "logo.png", "image/png", Picture, inline: true);
        draft = await SaveAsync(browser, draft, new(new(null, user.Address), [new("Ann", "ann@example.org")], [], [], "Plain",
            $"<div>Hello <b>Ann</b></div><div>1 &lt; 2</div><img src=\"{picture.Url}\"><div>--&nbsp;</div><div>Zoë</div>", IsPlainText: true));
        Assert.DoesNotContain("<b>", draft.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("<img", draft.Html, StringComparison.Ordinal);

        // A text has no place for a picture, so it goes along as a file.
        Assert.False(Assert.Single(draft.Attachments).IsInline);

        await WaitAsync(browser, (await SendAsync(browser, draft)).Id, SendStates.Done);
        var data = Assert.Single(server.Submission.Received, message => message.From == user.Address).Data;
        var message = await MimeMessage.LoadAsync(new MemoryStream(Encoding.Latin1.GetBytes(data)), _token);
        Assert.Null(message.HtmlBody);
        Assert.Equal(["Hello Ann", "1 < 2", "-- ", "Zoë"], message.TextBody!.ReplaceLineEndings("\n").Split('\n').Where(line => line.Length > 0));
        Assert.Equal("logo.png", Assert.Single(message.Attachments).ContentDisposition!.FileName);
    }

    [Fact]
    public async Task An_answer_in_plain_text_quotes_with_marks_and_leaves_foreign_pictures_out()
    {
        var builder = new BodyBuilder { HtmlBody = "<p>See <b>this</b><img src=\"cid:pic\"></p>" };
        builder.LinkedResources.Add("pic.png", Picture, new("image", "png")).ContentId = "pic";
        var letter = MailServer.Letter("Plan");
        letter.Body = builder.ToMessageBody();
        var user = await TestUser.SignInAsync(server, letter);
        using var browser = user.OpenBrowser(server);
        var draft = await CreateAsync(browser, new("reply", (await FindFirstAsync(browser, "inbox")).Id, IsPlainText: true));
        Assert.True(draft.IsPlainText);
        Assert.Contains("<div>&gt; See this</div>", draft.Html.Replace("&nbsp;", " ", StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.DoesNotContain("<blockquote", draft.Html, StringComparison.Ordinal);
        Assert.Empty(draft.Attachments);

        // Back to formatting, the text stays as it is.
        var changed = await SaveAsync(browser, draft, ContentOf(draft) with { IsPlainText = false });
        Assert.False(changed.IsPlainText);
        Assert.Contains("See this", changed.Html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Whoever_undoes_in_time_gets_the_draft_back_and_nothing_leaves()
    {
        var user = await TestUser.SignInAsync(server);
        using var browser = user.OpenBrowser(server);
        var draft = await WriteAsync(browser, user.Address, "ann@example.org");
        var item = await SendAsync(browser, draft, undoSeconds: 60);
        Assert.Equal((SendStates.Scheduled, true), (item.State, item.IsCancellable));

        // While it waits nobody changes it, and a repeated request does not send twice.
        using var locked = await browser.PutAsJsonAsync($"api/v1/drafts/{draft.Id}", ContentOf(draft), CowlookJsonContext.Default.DraftContent, _token);
        await locked.AssertProblemAsync(409, ProblemCodes.DraftLocked);
        Assert.Equal(item.Id, (await SendAsync(browser, draft, undoSeconds: 60)).Id);

        var canceled = await PostAsync(browser, $"outbox/{item.Id}/actions/cancel", CowlookJsonContext.Default.OutboxItem);
        Assert.Equal(SendStates.Canceled, canceled.State);
        Assert.Null((await GetAsync(browser, $"drafts/{draft.Id}", CowlookJsonContext.Default.Draft)).LockedBy);
        Assert.DoesNotContain(server.Submission.Received, message => message.From == user.Address);
    }

    [Theory]
    [InlineData("ben@denied.test", "ann@example.org", SendStates.Failed, ProblemCodes.SenderDenied)]
    [InlineData(null, "ann@nobody.test", SendStates.Failed, ProblemCodes.RecipientRefused)]
    [InlineData(null, "ann@busy.test", SendStates.Waiting, ProblemCodes.ProviderUnreachable)]
    [InlineData(null, "ann@broken.test", SendStates.Unknown, null)]
    public async Task What_the_server_refuses_is_told_and_the_text_is_kept(string? from, string to, string state, string? problem)
    {
        var user = await TestUser.SignInAsync(server);
        using var browser = user.OpenBrowser(server);
        var draft = await WriteAsync(browser, from ?? user.Address, to);
        var item = await WaitAsync(browser, (await SendAsync(browser, draft)).Id, state);
        Assert.Equal(problem, item.Problem);

        // Whatever happened, the person can take the text back and go on.
        if (state == SendStates.Waiting)
        {
            await PostAsync(browser, $"outbox/{item.Id}/actions/cancel", CowlookJsonContext.Default.OutboxItem);
        }
        else if (state == SendStates.Unknown)
        {
            using var decided = await browser.PostAsJsonAsync($"api/v1/outbox/{item.Id}/actions/resolve", new("returnToDraft"), CowlookJsonContext.Default.OutboxDecision, _token);
            decided.EnsureSuccessStatusCode();
        }

        var back = await GetAsync(browser, $"drafts/{draft.Id}", CowlookJsonContext.Default.Draft);
        Assert.Equal((draft.Html, null), (back.Html, back.LockedBy));
    }

    [Fact]
    public async Task A_message_with_an_unknown_fate_is_sent_again_only_when_somebody_says_so()
    {
        var user = await TestUser.SignInAsync(server);
        using var browser = user.OpenBrowser(server);
        var draft = await WriteAsync(browser, user.Address, "ann@broken.test");
        var item = await WaitAsync(browser, (await SendAsync(browser, draft)).Id, SendStates.Unknown);
        Assert.Single(server.Submission.Received, message => message.From == user.Address);

        using var decided = await browser.PostAsJsonAsync($"api/v1/outbox/{item.Id}/actions/resolve", new("treatAsSent"), CowlookJsonContext.Default.OutboxDecision, _token);
        decided.EnsureSuccessStatusCode();
        await WaitAsync(browser, item.Id, SendStates.Done);
        Assert.Single(server.Submission.Received, message => message.From == user.Address);
        using var other = await server.Mail.OpenAsync(user.Address);
        var sent = await other.GetFolderAsync("Sent", _token);
        await sent.OpenAsync(MailKit.FolderAccess.ReadOnly, _token);
        Assert.Equal(1, sent.Count);
    }

    [Fact]
    public async Task A_message_with_an_unknown_fate_that_comes_back_to_its_sender_has_been_sent()
    {
        var user = await TestUser.SignInAsync(server);
        using var browser = user.OpenBrowser(server);
        var draft = await CreateAsync(browser, new("new"));
        draft = await SaveAsync(browser, draft, new(new(null, user.Address), [new(null, "ann@broken.test")], [], [new(null, "hidden@example.org")], "To: everybody", "<p>Hello</p>"));
        var item = await WaitAsync(browser, (await SendAsync(browser, draft)).Id, SendStates.Unknown);

        // What left can be looked at, with those only the sender knows about.
        Assert.True(item.HasMessage);
        using (var response = await browser.GetAsync($"api/v1/outbox/{item.Id}/message", _token))
        {
            Assert.Equal("To_ everybody.eml", response.Content.Headers.ContentDisposition?.FileNameStar);
            Assert.Equal("hidden@example.org", (await MimeMessage.LoadAsync(await response.Content.ReadAsStreamAsync(_token), _token)).Bcc.Mailboxes.Single().Address);
            using var stranger = (await TestUser.SignInAsync(server)).OpenBrowser(server);
            Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync($"api/v1/outbox/{item.Id}/message", _token)).StatusCode);
        }

        var left = Assert.Single(server.Submission.Received, message => message.From == user.Address).Data;
        await user.DeliverAsync(server, "INBOX", await MimeMessage.LoadAsync(new MemoryStream(Encoding.Latin1.GetBytes(left)), _token));
        server.Services.GetRequiredService<OutboxWorker>().Wake();
        for (var attempt = 0; attempt < 100 && item.State != SendStates.Done; attempt++)
        {
            await Task.Delay(100, _token);
            item = Assert.Single((await GetAsync(browser, "outbox", CowlookJsonContext.Default.OutboxList)).Items);
        }

        Assert.Equal((SendStates.Done, false, 0), (item.State, item.HasMessage, item.Warnings.Count));
        Assert.Equal(HttpStatusCode.NotFound, (await browser.GetAsync($"api/v1/outbox/{item.Id}/message", _token)).StatusCode);
        Assert.Single(server.Submission.Received, message => message.From == user.Address);
        Assert.Equal(1, await server.Mail.CountAsync(user.Address, "Sent"));
    }

    [Fact]
    public async Task A_copy_that_could_not_be_stored_is_stored_later()
    {
        var user = await TestUser.SignInAsync(server);
        using var browser = user.OpenBrowser(server);
        var item = await WaitAsync(browser, (await SendAsync(browser, await WriteAsync(browser, user.Address, "ann@broken.test"))).Id, SendStates.Unknown);
        await server.Services.InScopeAsync(user.Scope, async services =>
        {
            // As it is after a mailbox was full for a day.
            var outbox = services.GetRequiredService<IOutboxRepository>();
            var stored = (await outbox.FindAsync(user.Scope, item.Id, _token))!;
            Assert.True(await outbox.UpdateAsync(user.Account, stored with { State = SendStates.Done, Warnings = [OutboxWarnings.SentCopyNotSaved], FinishedAt = DateTimeOffset.UtcNow.AddDays(-3) }, [SendStates.Unknown], _token));
        });
        item = Assert.Single((await GetAsync(browser, "outbox", CowlookJsonContext.Default.OutboxList)).Items);
        Assert.Equal((SendStates.Done, true), (item.State, item.HasMessage));
        for (var attempt = 0; attempt < 2; attempt++)
        {
            using var response = await browser.PostAsync($"api/v1/outbox/{item.Id}/actions/store-sent-copy", null, _token);
            Assert.Empty((await response.Content.ReadFromJsonAsync(CowlookJsonContext.Default.OutboxItem, _token))!.Warnings);
            Assert.Equal(1, await server.Mail.CountAsync(user.Address, "Sent"));
        }

        Assert.Empty((await GetAsync(browser, "outbox", CowlookJsonContext.Default.OutboxList)).Items);
    }

    [Fact]
    public async Task A_message_for_later_can_leave_at_another_time_or_now()
    {
        var user = await TestUser.SignInAsync(server);
        using var browser = user.OpenBrowser(server);
        var draft = await WriteAsync(browser, user.Address, "ann@example.org");
        using var sent = await browser.PostAsJsonAsync($"api/v1/drafts/{draft.Id}/actions/send", new(draft.Etag, 0, DateTimeOffset.UtcNow.AddDays(2)), CowlookJsonContext.Default.SendRequest, _token);
        var item = (await sent.Content.ReadFromJsonAsync(CowlookJsonContext.Default.OutboxItem, _token))!;
        var later = new DateTimeOffset(DateTime.UtcNow.Date.AddDays(5), TimeSpan.Zero);
        Assert.Equal((SendStates.Scheduled, later), await RescheduleAsync(later));
        Assert.DoesNotContain(server.Submission.Received, message => message.From == user.Address);
        Assert.Equal(SendStates.Scheduled, (await RescheduleAsync(null)).State);
        await WaitAsync(browser, item.Id, SendStates.Done);
        using var late = await browser.PostAsJsonAsync($"api/v1/outbox/{item.Id}/actions/reschedule", new(later), CowlookJsonContext.Default.OutboxReschedule, _token);
        await late.AssertProblemAsync(409, ProblemCodes.TooLate);

        async Task<(string State, DateTimeOffset? NotBefore)> RescheduleAsync(DateTimeOffset? time)
        {
            using var response = await browser.PostAsJsonAsync($"api/v1/outbox/{item.Id}/actions/reschedule", new(time), CowlookJsonContext.Default.OutboxReschedule, _token);
            var changed = (await response.Content.ReadFromJsonAsync(CowlookJsonContext.Default.OutboxItem, _token))!;
            return (changed.State, changed.NotBefore);
        }
    }

    [Fact]
    public async Task A_draft_without_a_copy_in_the_mailbox_can_be_found()
    {
        var user = await TestUser.SignInAsync(server);
        using var browser = user.OpenBrowser(server);
        var draft = await WriteAsync(browser, user.Address, "ann@example.org");
        await CreateAsync(browser, new("new"));
        Assert.Empty(await FindAsync());
        await server.Services.InScopeAsync(user.Scope, async services =>
        {
            var drafts = services.GetRequiredService<IDraftRepository>();
            var stored = (await drafts.FindAsync(user.Scope, draft.Id, _token))!;
            await using var transaction = await services.GetRequiredService<IUnitOfWork>().BeginAsync(_token);
            Assert.True(await drafts.UpdateAsync(user.Account, stored with { UpdatedAt = stored.UpdatedAt.AddMinutes(-10) }, stored.Revision, expectedLock: null, change: 1, _token));
            await transaction.CommitAsync(_token);
        });
        Assert.Equal((draft.Id, true), Assert.Single(await FindAsync()));
        (await browser.PostAsync($"api/v1/drafts/{draft.Id}/actions/store-copy", null, _token)).EnsureSuccessStatusCode();
        Assert.Empty(await FindAsync());

        async Task<IEnumerable<(Guid, bool)>> FindAsync() => (await GetAsync(browser, "drafts?onlyHere=true", CowlookJsonContext.Default.DraftList)).Items.Select(item => (item.Id, item.IsOnlyHere));
    }

    [Fact]
    public async Task What_the_mail_server_would_refuse_for_its_size_is_not_even_queued()
    {
        using var small = new FakeSubmission(maxSize: 200_000);
        await using var host = server.StartAnother(await server.CreateDatabaseAsync(), null, ("Cowlook:BackEnds:mailcow:Smtp:Port", $"{small.Port}"));
        var user = await TestUser.SignInAsync(host);
        using var browser = user.OpenBrowser(host);
        Assert.Equal(200_000, (await GetAsync(browser, "senders", CowlookJsonContext.Default.SenderOptions)).MaxMessageBytes);

        // On the disk it would fit.
        var draft = await WriteAsync(browser, user.Address, "ann@example.org");
        var file = await UploadAsync(browser, draft.Id, "plan.bin", "application/octet-stream", new byte[150_000]);
        using (var refused = await browser.PostAsJsonAsync($"api/v1/drafts/{draft.Id}/actions/send", new(draft.Etag, 0), CowlookJsonContext.Default.SendRequest, _token))
        {
            Assert.Equal(ProblemCodes.MessageTooLarge, (await refused.Content.ReadFromJsonAsync(CowlookJsonContext.Default.Problem, _token))!.Code);
        }

        using (await browser.DeleteAsync($"api/v1/drafts/{draft.Id}/attachments/{file.Id}", _token))
        {
            await WaitAsync(browser, (await SendAsync(browser, await GetAsync(browser, $"drafts/{draft.Id}", CowlookJsonContext.Default.Draft))).Id, SendStates.Done);
        }

        Assert.Single(small.Received);
    }

    [Fact]
    public async Task After_a_restart_nothing_is_sent_twice_and_nothing_is_forgotten()
    {
        var database = await server.CreateDatabaseAsync();
        var clock = new TestClock();
        TestUser user;
        OutboxItem waiting;
        SendOperationDto interrupted;
        await using (var first = server.StartAnother(database, clock))
        {
            user = await TestUser.SignInAsync(first);
            using var browser = user.OpenBrowser(first);
            waiting = await SendAsync(browser, await WriteAsync(browser, user.Address, "ann@example.org"), undoSeconds: 60);
            var now = clock.GetUtcNow();
            interrupted = new(Guid.CreateVersion7(), user.Account.AccountId, Guid.CreateVersion7(), SendStates.Running, SendStages.Submitting, user.Address, "Test", ["ben@example.org"],
                "interrupted@example.test", now, now.AddDays(1), null, Attempts: 1, DataStartedAt: now, null, null, null, [], now, null);
            await first.Services.InScopeAsync(user.Scope, async services =>
            {
                await using var transaction = await services.GetRequiredService<IUnitOfWork>().BeginAsync(_token);
                services.GetRequiredService<IOutboxRepository>().Add(user.Account, interrupted);
                await transaction.CommitAsync(_token);
            });
        }

        clock.Advance(TimeSpan.FromMinutes(2));
        await using var second = server.StartAnother(database, clock);
        using var later = user.OpenBrowser(second);
        await WaitAsync(later, waiting.Id, SendStates.Done);
        await WaitAsync(later, interrupted.Id, SendStates.Unknown);
        Assert.Equal(["ann@example.org"], Assert.Single(server.Submission.Received, message => message.From == user.Address).Recipients);
    }

    [Fact]
    public async Task An_answer_quotes_the_original_goes_to_everybody_and_marks_it_as_answered()
    {
        var letter = MailServer.Letter("Plans", "See you at eight", to: "me@example.test, Cleo <cleo@example.org>");
        var user = await TestUser.SignInAsync(server, letter);
        using var browser = user.OpenBrowser(server);
        var message = await FindFirstAsync(browser, "inbox");
        var draft = await CreateAsync(browser, new("replyAll", message.Id, TimeZone: "Europe/Berlin", Language: "de"));
        Assert.Equal(("RE: Plans", "replyAll"), (draft.Subject, draft.Mode));
        Assert.Contains(draft.To, address => address.Address == "ben@example.org");
        Assert.Contains(draft.To.Concat(draft.Cc), address => address.Address == "cleo@example.org");
        Assert.Contains("See you at eight", draft.Html, StringComparison.Ordinal);
        Assert.Contains("Dienstag, 1. Dezember 2026 09:00", draft.Html, StringComparison.Ordinal);

        await WaitAsync(browser, (await SendAsync(browser, draft)).Id, SendStates.Done);
        var (_, _, _, data) = Assert.Single(server.Submission.Received, sent => sent.From == user.Address);
        var sent = await MimeMessage.LoadAsync(new MemoryStream(Encoding.Latin1.GetBytes(data)), _token);
        Assert.Equal((letter.MessageId, letter.MessageId), (sent.InReplyTo, Assert.Single(sent.References)));
        await user.SynchronizeAsync(server);
        Assert.True((await FindFirstAsync(browser, "inbox")).IsAnswered);

        // The message says when that was and leads to the answer. Under another subject it is another conversation, but still an answer.
        var copy = await FindFirstAsync(browser, "sent");
        var info = (await GetAsync(browser, $"messages/{message.Id}/body", CowlookJsonContext.Default.MessageBody)).Info;
        Assert.Equal((copy.Id, copy.SentAt, null), (info.Reply?.MessageId, info.Reply?.SentAt, info.Forward));
        var forward = await CreateAsync(browser, new("forward", message.Id));
        forward = await SaveAsync(browser, forward, ContentOf(forward) with { To = [new(null, "ann@example.org")], Subject = "FW: Something else" });
        await WaitAsync(browser, (await SendAsync(browser, forward)).Id, SendStates.Done);
        await user.SynchronizeAsync(server);
        var later = MailServer.Letter("Re: RE: Plans");
        later.References.AddRange([letter.MessageId!, sent.MessageId!]);
        await user.DeliverAsync(server, "Sent", later);
        info = (await GetAsync(browser, $"messages/{message.Id}/body", CowlookJsonContext.Default.MessageBody)).Info;
        Assert.Equal(copy.Id, info.Reply?.MessageId);
        Assert.NotEqual(copy.Id, Assert.IsType<SentAnswer>(info.Forward).MessageId);

        // Having written from the own address changes nothing about it.
        var options = await GetAsync(browser, "senders", CowlookJsonContext.Default.SenderOptions);
        Assert.Equal((user.Address, "system", true), (Assert.Single(options.Identities).Address, options.Identities[0].Origin, options.Identities[0].IsDefault));
        Assert.Equal("RE: Plans", (await CreateAsync(browser, new("reply", message.Id))).Subject);
    }

    [Fact]
    public async Task Whoever_has_sent_something_can_still_answer_and_keeps_the_own_address()
    {
        var user = await TestUser.SignInAsync(server, MailServer.Letter("Plans"));
        using var browser = user.OpenBrowser(server);
        var before = (await GetAsync(browser, "senders", CowlookJsonContext.Default.SenderOptions)).Identities;
        await WaitAsync(browser, (await SendAsync(browser, await WriteAsync(browser, user.Address, "ann@example.org"))).Id, SendStates.Done);
        Assert.Equal(before, (await GetAsync(browser, "senders", CowlookJsonContext.Default.SenderOptions)).Identities);
        var answer = await CreateAsync(browser, new("reply", (await FindFirstAsync(browser, "inbox")).Id));
        Assert.Equal((user.Address, "ben@example.org"), (answer.From.Address, Assert.Single(answer.To).Address));
    }

    [Fact]
    public async Task A_forwarded_message_takes_the_files_along()
    {
        var builder = new BodyBuilder { TextBody = "See the file" };
        builder.Attachments.Add("report.txt", "numbers"u8.ToArray(), new ContentType("text", "plain"));
        var letter = MailServer.Letter("Report");
        letter.Body = builder.ToMessageBody();
        var user = await TestUser.SignInAsync(server, letter);
        using var browser = user.OpenBrowser(server);
        var draft = await CreateAsync(browser, new("forward", (await FindFirstAsync(browser, "inbox")).Id));
        Assert.Equal(("FW: Report", "report.txt"), (draft.Subject, Assert.Single(draft.Attachments).Name));
        Assert.Empty(draft.To);
        draft = await SaveAsync(browser, draft, ContentOf(draft) with { To = [new(null, "ann@example.org")] });
        await WaitAsync(browser, (await SendAsync(browser, draft)).Id, SendStates.Done);
        var (_, _, _, data) = Assert.Single(server.Submission.Received, sent => sent.From == user.Address);
        var sent = await MimeMessage.LoadAsync(new MemoryStream(Encoding.Latin1.GetBytes(data)), _token);
        Assert.Equal("numbers", Assert.IsType<TextPart>(Assert.Single(sent.Attachments)).Text.TrimEnd());
    }

    [Fact]
    public async Task A_message_is_written_once_more_with_everything_but_its_history()
    {
        var builder = new BodyBuilder { HtmlBody = "<p>Hello all</p><p><img src=\"cid:logo\"></p>" };
        builder.LinkedResources.Add("logo.png", Picture, new ContentType("image", "png")).ContentId = "logo";
        builder.Attachments.Add("report.txt", "numbers"u8.ToArray(), new ContentType("text", "plain"));
        var letter = MailServer.Letter("Re: Report", from: "Ben Carter <ben@example.org>");
        letter.To.Clear();
        letter.To.Add(new MailboxAddress("Ann", "ann@example.org"));
        letter.Cc.Add(new MailboxAddress(null, "cleo@example.org"));
        (letter.InReplyTo, letter.Priority, letter.Body) = ("before@example.org", MessagePriority.Urgent, builder.ToMessageBody());
        letter.Headers[HeaderId.Importance] = "high";
        var user = await TestUser.SignInAsync(server, letter);
        using var browser = user.OpenBrowser(server);
        var original = await FindFirstAsync(browser, "inbox");
        var draft = await CreateAsync(browser, new("asNew", original.Id));
        Assert.Equal(("new", "Re: Report", "high", user.Address, null), (draft.Mode, draft.Subject, draft.Importance, draft.From.Address, draft.SourceMessageId));
        Assert.Equal((["ann@example.org"], ["cleo@example.org"]), (draft.To.Select(person => person.Address).ToArray(), draft.Cc.Select(person => person.Address).ToArray()), EqualityComparer<(string[], string[])>.Create(
            (left, right) => left.Item1.SequenceEqual(right.Item1) && left.Item2.SequenceEqual(right.Item2)));
        Assert.Contains("Hello all", draft.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("blockquote", draft.Html, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("report.txt", Assert.Single(draft.Attachments, file => file.Name != "image").Name);

        await WaitAsync(browser, (await SendAsync(browser, draft)).Id, SendStates.Done);
        var (_, _, _, data) = Assert.Single(server.Submission.Received, sent => sent.From == user.Address);
        var sent = await MimeMessage.LoadAsync(new MemoryStream(Encoding.Latin1.GetBytes(data)), _token);
        Assert.Equal((null, 0, 1), (sent.InReplyTo, sent.References.Count, sent.Attachments.Count()));
        Assert.Contains(sent.BodyParts, part => part.ContentType.IsMimeType("image", "png"));

        // The original has not been answered, and nobody else can take it as a beginning.
        await user.SynchronizeAsync(server);
        Assert.False((await FindFirstAsync(browser, "inbox")).IsAnswered);
        var stranger = await TestUser.SignInAsync(server);
        using var other = stranger.OpenBrowser(server);
        using var refused = await other.PostAsJsonAsync("api/v1/drafts", new("asNew", original.Id), CowlookJsonContext.Default.DraftSeed, _token);
        await refused.AssertProblemAsync(404, ProblemCodes.NotFound);
    }

    [Fact]
    public async Task Answers_can_go_somewhere_else_for_one_message()
    {
        var user = await TestUser.SignInAsync(server);
        using var browser = user.OpenBrowser(server);
        var draft = await WriteAsync(browser, user.Address, "ann@example.org");
        Assert.Empty(draft.ReplyTo!);
        draft = await SaveAsync(browser, draft, ContentOf(draft) with { ReplyTo = [new("The office", "office@example.org")] });
        Assert.Equal(new MailAddress("The office", "office@example.org"), Assert.Single(draft.ReplyTo!));
        Assert.Equal("office@example.org", Assert.Single((await GetAsync(browser, $"drafts/{draft.Id}", CowlookJsonContext.Default.Draft)).ReplyTo!).Address);
        await WaitAsync(browser, (await SendAsync(browser, draft)).Id, SendStates.Done);
        var data = Assert.Single(server.Submission.Received, message => message.From == user.Address).Data;
        var message = await MimeMessage.LoadAsync(new MemoryStream(Encoding.Latin1.GetBytes(data)), _token);
        Assert.Equal("office@example.org", message.ReplyTo.Mailboxes.Single().Address);
    }

    [Fact]
    public async Task Messages_are_attached_while_somebody_writes()
    {
        var user = await TestUser.SignInAsync(server, MailServer.Letter("First"), MailServer.Letter("Second"));
        using var browser = user.OpenBrowser(server);
        var folder = (await GetAsync(browser, "folders", CowlookJsonContext.Default.FolderListResponse)).Items.Single(folder => folder.Role == "inbox").Id;
        using var listed = await browser.PostAsJsonAsync("api/v1/messages/query", new(new([folder])), CowlookJsonContext.Default.MessageQuery, _token);
        var ids = (await listed.Content.ReadFromJsonAsync(CowlookJsonContext.Default.MessageWindow, _token))!.Items.Select(row => row.Message).OrderBy(message => message.Subject).Select(message => message.Id).ToArray();
        var draft = await WriteAsync(browser, user.Address, "ann@example.org");
        Assert.Equal(["First.eml"], await AttachAsync(browser, ids[0]));

        // Dropped once more it is there already.
        Assert.Equal(["Second.eml"], await AttachAsync(browser, ids[0], ids[1]));
        Assert.Equal(["First.eml", "Second.eml"], (await GetAsync(browser, $"drafts/{draft.Id}", CowlookJsonContext.Default.Draft)).Attachments.Select(file => file.Name));

        using var other = (await TestUser.SignInAsync(server)).OpenBrowser(server);
        var foreign = await CreateAsync(other, new("new"));
        using var refused = await other.PostAsJsonAsync($"api/v1/drafts/{foreign.Id}/actions/attach-messages", new([ids[0]]), CowlookJsonContext.Default.DraftMessagesRequest, _token);
        await refused.AssertProblemAsync(404, ProblemCodes.NotFound);

        async Task<IEnumerable<string>> AttachAsync(HttpClient writer, params Guid[] messages)
        {
            using var response = await writer.PostAsJsonAsync($"api/v1/drafts/{draft.Id}/actions/attach-messages", new(messages), CowlookJsonContext.Default.DraftMessagesRequest, _token);
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(_token));
            return (await response.Content.ReadFromJsonAsync(CowlookJsonContext.Default.DraftAttachmentList, _token))!.Items.Select(file => file.Name);
        }
    }

    [Fact]
    public async Task A_draft_is_in_the_mailbox_for_other_devices_and_is_continued_from_there()
    {
        var user = await TestUser.SignInAsync(server);
        using var browser = user.OpenBrowser(server);
        var draft = await WriteAsync(browser, user.Address, "ann@example.org");
        await StoreCopyAsync();
        draft = await SaveAsync(browser, draft, ContentOf(draft) with { Subject = "Second version" });
        await StoreCopyAsync();
        await user.SynchronizeAsync(server);

        // One copy, not one for each version, and it opens as the draft it is.
        var copy = await FindFirstAsync(browser, "drafts");
        Assert.Equal("Second version", copy.Subject);
        Assert.Equal(draft.Id, (await CreateAsync(browser, new("open", copy.Id))).Id);

        // Deleting it in the Drafts folder deletes the draft.
        var folder = (await GetAsync(browser, "folders", CowlookJsonContext.Default.FolderListResponse)).Items.Single(folder => folder.Role == "drafts");
        Assert.Equal(1, folder.Total);
        using var deleted = await browser.PostAsJsonAsync("api/v1/messages/batch", new(new([copy.Id], SourceFolderId: folder.Id), new("delete")), CowlookJsonContext.Default.MessageBatchRequest, _token);
        deleted.EnsureSuccessStatusCode();
        await Assert.ThrowsAsync<HttpRequestException>(() => browser.GetStringAsync($"api/v1/drafts/{draft.Id}", _token));

        async Task StoreCopyAsync()
        {
            using var response = await browser.PostAsync($"api/v1/drafts/{draft.Id}/actions/store-copy", null, _token);
            response.EnsureSuccessStatusCode();
        }
    }

    [Fact]
    public async Task A_typed_sender_is_checked_by_the_server_and_remembered_after_use()
    {
        var user = await TestUser.SignInAsync(server);
        using var browser = user.OpenBrowser(server);
        Assert.Equal("allowed", (await CheckAsync("alias@example.test")).Verdict);
        var denied = await CheckAsync("boss@denied.test");
        Assert.Equal(("denied", "server-refused"), (denied.Verdict, denied.Reason));
        Assert.Contains("not owned", denied.Detail, StringComparison.Ordinal);
        Assert.Equal("invalid", (await CheckAsync("not an address")).Reason);

        // Nobody signs for a domain the mail server does not serve, and a plus sign may be the only thing in the way.
        Assert.Null((await CheckAsync("alias@example.test")).Warning);
        Assert.Equal("domain-not-hosted", (await CheckAsync("alias@elsewhere.test")).Warning);
        Assert.Null(denied.Warning);
        Assert.Equal("plus-address", (await CheckAsync("boss+x@denied.test")).Warning);

        // Nothing leaves for a sender the server has already refused.
        var refused = await WriteAsync(browser, "boss@denied.test", "ann@example.org");
        using var response = await browser.PostAsJsonAsync($"api/v1/drafts/{refused.Id}/actions/send", new(refused.Etag, 0), CowlookJsonContext.Default.SendRequest, _token);
        await response.AssertProblemAsync(422, ProblemCodes.SenderNotGranted);

        var draft = await WriteAsync(browser, "alias@example.test", "ann@example.org");
        await WaitAsync(browser, (await SendAsync(browser, draft)).Id, SendStates.Done);
        var options = await GetAsync(browser, "senders", CowlookJsonContext.Default.SenderOptions);
        Assert.Equal(["system", "remembered"], options.Identities.Select(identity => identity.Origin));
        Assert.True(options.CanType);

        async Task<SenderVerdict> CheckAsync(string address)
        {
            var account = (await GetAsync(browser, "senders", CowlookJsonContext.Default.SenderOptions)).Identities[0].AccountId;
            using var answer = await browser.PostAsJsonAsync("api/v1/senders/actions/check", new(account, address), CowlookJsonContext.Default.SenderCheck, _token);
            return (await answer.Content.ReadFromJsonAsync(CowlookJsonContext.Default.SenderVerdict, _token))!;
        }
    }

    [Fact]
    public async Task A_sender_that_no_longer_works_says_so_until_it_does_again()
    {
        var user = await TestUser.SignInAsync(server);
        using var browser = user.OpenBrowser(server);
        var (account, alias) = (user.Account.AccountId.Value, $"{Guid.NewGuid():N}@example.test");
        using var added = await browser.PutAsJsonAsync("api/v1/identities", new(null, account, alias), CowlookJsonContext.Default.IdentityRequest, _token);
        added.EnsureSuccessStatusCode();
        Assert.Equal([null, SenderVerifications.Confirmed], await ReadAsync());
        server.Submission.Withdrawn[alias] = true;

        // The answer of a moment ago still counts, so the message gets as far as the mail server, which refuses it.
        await WaitAsync(browser, (await SendAsync(browser, await WriteAsync(browser, alias, "ann@example.org"))).Id, SendStates.Failed);
        Assert.Equal([null, SenderVerifications.Denied], await ReadAsync());
        Assert.Equal("denied", await AskAsync());
        server.Submission.Withdrawn.TryRemove(alias, out _);
        Assert.Equal("allowed", await AskAsync());
        Assert.Equal([null, SenderVerifications.Confirmed], await ReadAsync());

        async Task<IEnumerable<string?>> ReadAsync() => (await GetAsync(browser, "senders", CowlookJsonContext.Default.SenderOptions)).Identities.Select(identity => identity.Verification);

        async Task<string> AskAsync()
        {
            using var answer = await browser.PostAsJsonAsync("api/v1/senders/actions/check", new(account, alias, IsAgain: true), CowlookJsonContext.Default.SenderCheck, _token);
            return (await answer.Content.ReadFromJsonAsync(CowlookJsonContext.Default.SenderVerdict, _token))!.Verdict;
        }
    }

    [Fact]
    public async Task A_pattern_names_every_address_it_covers_and_the_server_decides_whether_it_may_exist()
    {
        var user = await TestUser.SignInAsync(server);
        using var browser = user.OpenBrowser(server);
        var account = user.Account.AccountId.Value;
        var archive = (await GetAsync(browser, "folders", CowlookJsonContext.Default.FolderListResponse)).Items.Single(folder => folder.Role == "archive").Id;
        var options = await PutAsync(new(null, account, "*@shop.test", "The shop", "team@example.org", IsDefault: true, SentFolder: archive));
        var pattern = Assert.Single(options.Identities, identity => identity.Address == "*@shop.test");
        Assert.Equal(("user", false, archive), (pattern.Origin, pattern.IsDefault, pattern.SentFolder));
        Assert.Contains("shop.test", options.Domains);
        Assert.Equal([new SenderGrant(account, user.Address, "ownAddress")], options.Grants);
        foreach (var refused in new[] { "*@denied.test", "*" })
        {
            using var response = await browser.PutAsJsonAsync("api/v1/identities", new(null, account, refused), CowlookJsonContext.Default.IdentityRequest, _token);
            await response.AssertProblemAsync(422, ProblemCodes.SenderNotGranted);
        }

        using (var response = await browser.PutAsJsonAsync("api/v1/identities", new(null, account, "*@other.test", SentFolder: Guid.NewGuid()), CowlookJsonContext.Default.IdentityRequest, _token))
        {
            await response.AssertProblemAsync(404, ProblemCodes.NotFound);
        }

        // Written twice, because the address is remembered after the first message and must not hide what the pattern says.
        for (var count = 1; count <= 2; count++)
        {
            await WaitAsync(browser, (await SendAsync(browser, await WriteAsync(browser, "sales@shop.test", "ann@example.org"))).Id, SendStates.Done);
            var sent = await MimeMessage.LoadAsync(new MemoryStream(Encoding.Latin1.GetBytes(server.Submission.Received.Last(message => message.From == "sales@shop.test").Data)), _token);
            Assert.Equal("team@example.org", Assert.Single(sent.ReplyTo.Mailboxes).Address);
            using var other = await server.Mail.OpenAsync(user.Address);
            var folder = await other.GetFolderAsync("Archive", _token);
            Assert.Equal(count, (await folder.OpenAsync(MailKit.FolderAccess.ReadOnly, _token), folder.Count).Count);
        }

        options = await GetAsync(browser, "senders", CowlookJsonContext.Default.SenderOptions);
        Assert.Equal("remembered", options.Identities.Single(identity => identity.Address == "sales@shop.test").Origin);
        options = await PutAsync(new(null, account, "alias@example.test", IsHidden: true));
        Assert.True(options.Identities.Single(identity => identity.Address == "alias@example.test").IsHidden);

        async Task<SenderOptions> PutAsync(IdentityRequest request)
        {
            using var response = await browser.PutAsJsonAsync("api/v1/identities", request, CowlookJsonContext.Default.IdentityRequest, _token);
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(_token));
            return (await response.Content.ReadFromJsonAsync(CowlookJsonContext.Default.SenderOptions, _token))!;
        }
    }

    [Fact]
    public async Task Two_browsers_do_not_overwrite_each_other()
    {
        var user = await TestUser.SignInAsync(server);
        using var browser = user.OpenBrowser(server);
        var draft = await WriteAsync(browser, user.Address, "ann@example.org");
        await SaveAsync(browser, draft, ContentOf(draft) with { Subject = "First" });
        using var request = new HttpRequestMessage(HttpMethod.Put, $"api/v1/drafts/{draft.Id}") { Content = JsonContent.Create(ContentOf(draft) with { Subject = "Second" }, CowlookJsonContext.Default.DraftContent) };
        request.Headers.IfMatch.Add(EntityTagHeaderValue.Parse(draft.Etag));
        using var response = await browser.SendAsync(request, _token);
        Assert.Equal("\"3\"", (await response.AssertProblemAsync(412, ProblemCodes.StateMismatch)).CurrentEtag);
    }

    /// <summary>The recipient gets the picture with the message, whatever happens to the signature.</summary>
    [Fact]
    public async Task The_picture_of_a_signature_leaves_with_every_message()
    {
        var user = await TestUser.SignInAsync(server);
        using var browser = user.OpenBrowser(server);
        var account = user.Account.AccountId.Value;
        var logo = await AddPictureAsync(Picture);
        Assert.Equal((true, "image/png"), (logo.IsInline, logo.MediaType));
        Assert.Equal(Picture, await browser.GetByteArrayAsync(logo.Url!.TrimStart('/'), _token));
        using var stranger = (await TestUser.SignInAsync(server)).OpenBrowser(server);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync(logo.Url.TrimStart('/'), _token)).StatusCode);

        var signature = Assert.Single((await PutSignatureAsync(browser, new(null, account, "Work", $"<p>Ann</p><img alt=\"Logo\" src=\"{logo.Url}\">"))).Signatures);
        Assert.Equal($"<p>Ann</p><img alt=\"Logo\" src=\"{logo.Url}\">", signature.Html);
        Assert.DoesNotContain("images", Assert.Single((await PutSignatureAsync(stranger, new(null, await OwnAsync(stranger), "Mine", signature.Html))).Signatures).Html, StringComparison.Ordinal);
        using var chosen = await browser.PutAsJsonAsync("api/v1/identities", new(null, account, user.Address, null, null, IsDefault: true, signature.Id), CowlookJsonContext.Default.IdentityRequest, _token);
        chosen.EnsureSuccessStatusCode();

        // The message has a copy of its own. The editor goes on naming the one of the signature, and there is still only one copy.
        var draft = await CreateAsync(browser, new("new"));
        var copy = Assert.Single(draft.Attachments);
        Assert.Contains($"<img alt=\"Logo\" src=\"{copy.Url}\">", draft.Html, StringComparison.Ordinal);
        draft = await SaveAsync(browser, draft, ContentOf(draft) with { To = [new(null, "ann@example.org")], Subject = "Logo", Html = $"<p>Hello</p>{signature.Html}" });
        draft = await SaveAsync(browser, draft, ContentOf(draft) with { Html = $"<p>Hello again</p>{signature.Html}" });
        Assert.Equal(copy.Id, Assert.Single(draft.Attachments).Id);
        Assert.Contains(copy.Url!, draft.Html, StringComparison.Ordinal);
        var clean = await browser.PostAsJsonAsync("api/v1/texts/actions/clean", new(signature.Html, draft.Id), CowlookJsonContext.Default.TextCleanRequest, _token);
        Assert.Equal(signature.Html, (await clean.Content.ReadFromJsonAsync(CowlookJsonContext.Default.CleanedText, _token))!.Html);

        // A text without formatting has no place for it, and it is no file somebody wanted to send.
        var plain = await SaveAsync(browser, draft, ContentOf(draft) with { IsPlainText = true });
        Assert.Empty(plain.Attachments);
        draft = await SaveAsync(browser, plain, ContentOf(plain) with { IsPlainText = false, Html = draft.Html });
        using var gone = await browser.DeleteAsync($"api/v1/signatures/{signature.Id}", _token);
        gone.EnsureSuccessStatusCode();
        await WaitAsync(browser, (await SendAsync(browser, draft)).Id, SendStates.Done);
        var data = Assert.Single(server.Submission.Received, message => message.From == user.Address).Data;
        using var letter = await MimeKit.MimeMessage.LoadAsync(new MemoryStream(System.Text.Encoding.Latin1.GetBytes(data)), _token);
        var part = Assert.Single(letter.BodyParts.OfType<MimeKit.MimePart>(), part => part.ContentType.IsMimeType("image", "png"));
        Assert.Contains($"cid:{part.ContentId}", letter.HtmlBody, StringComparison.Ordinal);
        using var content = new MemoryStream();
        await part.Content!.DecodeToAsync(content, _token);
        Assert.Equal(Picture, content.ToArray());

        using var text = await PostPictureAsync("Hello, this is no picture"u8.ToArray());
        await text.AssertProblemAsync(415, ProblemCodes.UnsupportedMediaType);
        using var large = await PostPictureAsync([.. Picture, .. new byte[SignatureRequest.MaxPictureBytes]]);
        await large.AssertProblemAsync(413, ProblemCodes.PayloadTooLarge);

        async Task<Guid> OwnAsync(HttpClient other) => (await other.GetFromJsonAsync("api/v1/senders", CowlookJsonContext.Default.SenderOptions, _token))!.Identities[0].AccountId;

        async Task<HttpResponseMessage> PostPictureAsync(byte[] bytes)
        {
            using var body = new ByteArrayContent(bytes) { Headers = { ContentType = new("image/png") } };
            return await browser.PostAsync("api/v1/signatures/pictures?name=logo.png", body, _token);
        }

        async Task<DraftAttachment> AddPictureAsync(byte[] bytes)
        {
            using var response = await PostPictureAsync(bytes);
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(_token));
            return (await response.Content.ReadFromJsonAsync(CowlookJsonContext.Default.DraftAttachment, _token))!;
        }
    }

    [Fact]
    public async Task A_template_made_from_a_message_keeps_its_pictures()
    {
        var user = await TestUser.SignInAsync(server);
        using var browser = user.OpenBrowser(server);
        var draft = await CreateAsync(browser, new("new"));
        var picture = await UploadAsync(browser, draft.Id, "plan.png", "image/png", Picture, inline: true);
        var template = Assert.Single((await PutSignatureAsync(browser, new(null, draft.AccountId, "Plan", $"<p>The plan</p><img src=\"{picture.Url}\">", IsTemplate: true))).Signatures);
        Assert.Matches("^<p>The plan</p><img src=\"/api/v1/images/signatures/[0-9a-f-]{36}\">$", template.Html);
        using var deleted = await browser.DeleteAsync($"api/v1/drafts/{draft.Id}", _token);
        deleted.EnsureSuccessStatusCode();
        Assert.Equal(Picture, await browser.GetByteArrayAsync(template.Html.Split('"')[1].TrimStart('/'), _token));
    }

    private async Task<SenderOptions> PutSignatureAsync(HttpClient browser, SignatureRequest signature)
    {
        using var response = await browser.PutAsJsonAsync("api/v1/signatures", signature, CowlookJsonContext.Default.SignatureRequest, _token);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(_token));
        return (await response.Content.ReadFromJsonAsync(CowlookJsonContext.Default.SenderOptions, _token))!;
    }

    [Fact]
    public async Task An_account_has_signatures_for_every_address_that_has_no_choice_of_its_own()
    {
        var alias = $"{Guid.NewGuid():N}@example.test";
        var user = await TestUser.SignInAsync(server, MailServer.Letter("Plan", to: alias));
        using var browser = user.OpenBrowser(server);
        var account = user.Account.AccountId.Value;
        var letter = (await FindFirstAsync(browser, "inbox")).Id;
        await PutSignatureAsync(browser, new(null, account, "Long", "<p>Kind regards</p>"));
        var signatures = (await PutSignatureAsync(browser, new(null, account, "Short", "<p>Bye</p>"))).Signatures.ToDictionary(signature => signature.Name, signature => signature.Id);
        await PutSenderAsync(new(null, account, alias));
        Assert.Equal((null, null), (await BeginAsync(new("new")), await BeginAsync(new("reply", letter))));

        using var chosen = await browser.PatchAsJsonAsync("api/v1/settings", new(Mail: new(Compose: new(Signatures: [new(account, signatures["Long"], signatures["Short"])]))), CowlookJsonContext.Default.ViewSettingsPatch, _token);
        Assert.True(chosen.IsSuccessStatusCode, await chosen.Content.ReadAsStringAsync(_token));
        Assert.Equal(("Long", "Short", "Short"), (await BeginAsync(new("new")), await BeginAsync(new("reply", letter)), await BeginAsync(new("forward", letter))));

        // A sender can have another one, or none at all.
        await PutSenderAsync(new(null, account, alias, SignatureForReply: signatures["Long"]));
        Assert.Equal("Long", await BeginAsync(new("reply", letter)));
        await PutSenderAsync(new(null, account, alias, SignatureForReply: Signature.None));
        Assert.Equal(("Long", null), (await BeginAsync(new("new")), await BeginAsync(new("reply", letter))));

        await PutSenderAsync(new(null, account, alias));
        using var gone = await browser.DeleteAsync($"api/v1/signatures/{signatures["Short"]}", _token);
        gone.EnsureSuccessStatusCode();
        Assert.Equal(("Long", null), (await BeginAsync(new("new")), await BeginAsync(new("reply", letter))));

        async Task<string?> BeginAsync(DraftSeed seed)
        {
            var draft = await CreateAsync(browser, seed);
            Assert.Equal(seed.Mode == "new" ? user.Address : alias, draft.From.Address);
            return draft.Html.Contains("Kind regards", StringComparison.Ordinal) ? "Long" : draft.Html.Contains("Bye", StringComparison.Ordinal) ? "Short" : null;
        }

        async Task PutSenderAsync(IdentityRequest request)
        {
            using var response = await browser.PutAsJsonAsync("api/v1/identities", request, CowlookJsonContext.Default.IdentityRequest, _token);
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(_token));
        }
    }

    [Fact]
    public async Task A_signature_is_cleaned_and_stands_in_new_messages()
    {
        var user = await TestUser.SignInAsync(server);
        using var browser = user.OpenBrowser(server);
        var account = user.Account.AccountId.Value;
        var options = await PutAsync("signatures", new SignatureRequest(null, account, "Work", "<p>Kind regards<script>alert(1)</script></p>"), CowlookJsonContext.Default.SignatureRequest);
        var signature = Assert.Single(options.Signatures);
        Assert.Equal("<p>Kind regards</p>", signature.Html);
        options = await PutAsync("identities", new IdentityRequest(null, account, user.Address, "Zoë", "team@example.org", IsDefault: true, signature.Id), CowlookJsonContext.Default.IdentityRequest);
        Assert.Equal(("Zoë", "system"), (Assert.Single(options.Identities).DisplayName, options.Identities[0].Origin));
        var draft = await CreateAsync(browser, new("new"));
        Assert.Equal("Zoë", draft.From.Name);
        Assert.Contains("Kind regards", draft.Html, StringComparison.Ordinal);

        async Task<SenderOptions> PutAsync<T>(string path, T body, JsonTypeInfo<T> type)
        {
            using var response = await browser.PutAsJsonAsync($"api/v1/{path}", body, type, _token);
            response.EnsureSuccessStatusCode();
            return (await response.Content.ReadFromJsonAsync(CowlookJsonContext.Default.SenderOptions, _token))!;
        }
    }
}
