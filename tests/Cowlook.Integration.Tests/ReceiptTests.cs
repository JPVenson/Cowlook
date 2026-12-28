using System.Net.Http.Json;
using System.Text;
using Cowlook.Contracts;
using Cowlook.Core.Repositories;
using MimeKit;
using Xunit;
using static Cowlook.Integration.Tests.ComposeCalls;

namespace Cowlook.Integration.Tests;

/// <summary>Receipts somebody asks for (RFC 8098): sent once, only if the person agrees, and never to somebody unexpected.</summary>
public sealed class ReceiptTests(CowlookServer server)
{
    private static readonly CowlookJsonContext Contract = CowlookJsonContext.Default;
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_receipt_is_sent_once_and_the_message_is_marked_for_every_program()
    {
        var letter = Ask("Größe", "Ben Carter <ben@example.org>");
        var user = await TestUser.SignInAsync(server, letter);
        using var browser = user.OpenBrowser(server);
        var (id, asked) = await ReadAsync(browser);
        Assert.Equal(new(new("Ben Carter", "ben@example.org"), IsFromSender: true), asked);
        Assert.Equal(204, await AnswerAsync(browser, id, new(Send: true, Language: "de")));

        var (_, _, recipients, data) = Assert.Single(server.Submission.Received, message => message.From == user.Address);
        Assert.Equal(["ben@example.org"], recipients);
        var receipt = await MimeMessage.LoadAsync(new MemoryStream(Encoding.Latin1.GetBytes(data)), _token);
        var report = Assert.IsType<MultipartReport>(receipt.Body);
        Assert.Equal(("Gelesen: Größe", "disposition-notification", letter.MessageId, "auto-replied"), (receipt.Subject, report.ReportType, receipt.InReplyTo, receipt.Headers["Auto-Submitted"]));
        Assert.Contains("wurde geöffnet", ((TextPart)report[0]).Text, StringComparison.Ordinal);
        var fields = Assert.IsType<MessageDispositionNotification>(report[1]).Fields;
        Assert.Equal(($"rfc822;{user.Address}", $"<{letter.MessageId}>", "manual-action/MDN-sent-manually; displayed"), (fields["Final-Recipient"], fields["Original-Message-ID"], fields["Disposition"]));

        // Nobody is asked again, and the same request once more sends nothing.
        Assert.Null((await ReadAsync(browser)).Asked);
        Assert.Equal(204, await AnswerAsync(browser, id, new(Send: true)));
        Assert.Single(server.Submission.Received, message => message.From == user.Address);
        await user.SynchronizeAsync(server);
        Assert.Null((await ReadAsync(browser)).Asked);
        Assert.Contains("$MDNSent", await ReadKeywordsAsync(user), StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Whoever_declines_is_not_asked_again_and_sends_nothing()
    {
        var user = await TestUser.SignInAsync(server, Ask("Report", "ben@example.org"));
        using var browser = user.OpenBrowser(server);
        var (id, asked) = await ReadAsync(browser);
        Assert.NotNull(asked);
        Assert.Equal(204, await AnswerAsync(browser, id, new(Send: false)));
        Assert.Null((await ReadAsync(browser)).Asked);
        Assert.DoesNotContain(server.Submission.Received, message => message.From == user.Address);
        Assert.Contains("$MDNSent", await ReadKeywordsAsync(user), StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task A_receipt_to_somebody_else_needs_a_question()
    {
        var user = await TestUser.SignInAsync(server, Ask("Report", "\"Ben\" <spy@example.net>"));
        using var browser = user.OpenBrowser(server);
        var (id, asked) = await ReadAsync(browser);
        Assert.Equal(new(new(null, "spy@example.net"), IsFromSender: false), asked);
        Assert.Equal(400, await AnswerAsync(browser, id, new(Send: true, IsAutomatic: true)));
        Assert.DoesNotContain(server.Submission.Received, message => message.From == user.Address);
        Assert.NotNull((await ReadAsync(browser)).Asked);
    }

    [Fact]
    public async Task A_receipt_the_mail_server_refuses_can_be_tried_again()
    {
        var user = await TestUser.SignInAsync(server, Ask("Report", "ben@nobody.test"));
        using var browser = user.OpenBrowser(server);
        var (id, _) = await ReadAsync(browser);
        using (var response = await browser.PostAsJsonAsync($"api/v1/messages/{id}/actions/answer-receipt", new(Send: true), Contract.ReceiptAnswer, _token))
        {
            await response.AssertProblemAsync(422, ProblemCodes.RecipientRefused);
        }

        Assert.NotNull((await ReadAsync(browser)).Asked);
    }

    [Theory]
    [InlineData("ben@example.org, ann@example.org")]
    [InlineData("<ben@example.org> <ann@example.org>")]
    [InlineData("nobody")]
    [InlineData("")]
    public async Task A_request_without_exactly_one_address_is_ignored(string value)
    {
        var user = await TestUser.SignInAsync(server, Ask("Report", value));
        using var browser = user.OpenBrowser(server);
        Assert.Null((await ReadAsync(browser)).Asked);
    }

    [Fact]
    public async Task Spam_and_own_messages_ask_nobody()
    {
        var user = await TestUser.SignInAsync(server);
        using var browser = user.OpenBrowser(server);
        await user.DeliverAsync(server, "Junk", Ask("Spam", "ben@example.org"));
        Assert.Null((await ReadAsync(browser, "junk")).Asked);
        await user.DeliverAsync(server, "INBOX", Ask("Mine", user.Address));
        Assert.Null((await ReadAsync(browser)).Asked);
    }

    [Fact]
    public async Task A_message_can_ask_for_a_receipt()
    {
        var user = await TestUser.SignInAsync(server);
        using var browser = user.OpenBrowser(server);
        var draft = await WriteAsync(browser, user.Address, "ann@example.org");
        Assert.False(draft.RequestsReceipt);
        draft = await SaveAsync(browser, draft, ContentOf(draft) with { RequestsReceipt = true });
        Assert.True((await GetAsync(browser, $"drafts/{draft.Id}", Contract.Draft)).RequestsReceipt);
        await WaitAsync(browser, (await SendAsync(browser, draft)).Id, SendStates.Done);
        var data = Assert.Single(server.Submission.Received, message => message.From == user.Address).Data;
        Assert.Equal(user.Address, (await MimeMessage.LoadAsync(new MemoryStream(Encoding.Latin1.GetBytes(data)), _token)).Headers["Disposition-Notification-To"]);
    }

    private static MimeMessage Ask(string subject, string asker)
    {
        var letter = MailServer.Letter(subject);
        letter.Headers.Add("Disposition-Notification-To", asker);
        return letter;
    }

    private async Task<(Guid Id, ReceiptRequest? Asked)> ReadAsync(HttpClient browser, string role = "inbox")
    {
        var folders = await GetAsync(browser, "folders", Contract.FolderListResponse);
        using var response = await browser.PostAsJsonAsync("api/v1/messages/query", new(new([folders.Items.Single(folder => folder.Role == role).Id])), Contract.MessageQuery, _token);
        var id = Assert.Single((await response.Content.ReadFromJsonAsync(Contract.MessageWindow, _token))!.Items).Message.Id;
        return (id, (await GetAsync(browser, $"messages/{id}/body", Contract.MessageBody)).Info.Receipt);
    }

    private async Task<int> AnswerAsync(HttpClient browser, Guid id, ReceiptAnswer answer)
    {
        using var response = await browser.PostAsJsonAsync($"api/v1/messages/{id}/actions/answer-receipt", answer, Contract.ReceiptAnswer, _token);
        return (int)response.StatusCode;
    }

    private async Task<IEnumerable<string>> ReadKeywordsAsync(TestUser user)
    {
        using var client = await server.Mail.OpenAsync(user.Address);
        await client.Inbox.OpenAsync(MailKit.FolderAccess.ReadOnly, _token);
        return (await client.Inbox.FetchAsync(0, -1, new MailKit.FetchRequest(MailKit.MessageSummaryItems.Flags), _token))[0].Keywords;
    }
}
