using System.Net;
using System.Net.Http.Json;
using System.Text;
using Cowlook.Contracts;
using Xunit;

namespace Cowlook.Integration.Tests;

/// <summary>Messages that come from files, and the files a folder is saved as (specs/ui-02, section 7.6).</summary>
public sealed class MessageImportTests(CowlookServer server)
{
    private static readonly CowlookJsonContext Contract = CowlookJsonContext.Default;
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_saved_folder_comes_back_once_and_with_its_dates()
    {
        var old = MailServer.Letter("From another year");
        old.Date = new(2019, 5, 3, 10, 0, 0, TimeSpan.Zero);
        var user = await TestUser.SignInAsync(server, old, MailServer.Letter("Größe: 48 m²"));
        using var browser = user.OpenBrowser(server);
        using var plain = user.OpenBrowser(server, withApiHeaders: false);
        var inbox = await FindFolderAsync(browser, "inbox");
        var saved = await plain.GetByteArrayAsync($"api/v1/folders/{inbox}/export", _token);

        // Into the folder it came from nothing goes twice.
        Assert.Equal(new(2, 0, 2, 0, null), await ImportAsync(browser, inbox, saved));
        var archive = await FindFolderAsync(browser, "archive");
        Assert.Equal(new(2, 2, 0, 0, null), await ImportAsync(browser, archive, saved));
        Assert.Equal(new(2, 1, 0, 0, null), await ImportAsync(browser, await FindFolderAsync(browser, "trash"), saved, start: 1));
        await user.SynchronizeAsync(server);
        var there = await ReadAsync(browser, archive);
        Assert.Equal(["From another year", "Größe: 48 m²"], there.Select(message => message.Subject).Order());
        Assert.Equal((old.Date, false), there.Single(message => message.Subject == "From another year") is var message ? (message.ReceivedAt, message.IsUnread) : default);
    }

    [Fact]
    public async Task One_message_or_a_mailbox_of_another_program_is_understood_and_anything_else_refused()
    {
        var user = await TestUser.SignInAsync(server);
        using var browser = user.OpenBrowser(server);
        var archive = await FindFolderAsync(browser, "archive");
        const string first = "Subject: One\nMessage-ID: <one@x.example>\n\nFrom here\nFrom there is no separator without an empty line\n", second = "Subject: Two\n\nSecond\n";
        Assert.Equal(new(2, 2, 0, 0, null), await ImportAsync(browser, archive, Encoding.UTF8.GetBytes($"From ann@example.org Mon Jan  5 10:00:00 2026\n{first}\nFrom ben@example.org Mon Jan  5 11:00:00 2026\n{second}")));
        Assert.Equal(new(1, 0, 1, 0, null), await ImportAsync(browser, archive, Encoding.UTF8.GetBytes(first)));
        Assert.Equal(new(1, 1, 0, 0, null), await ImportAsync(browser, archive, "Subject: Three\r\n\r\nThird"u8.ToArray()));
        await user.SynchronizeAsync(server);
        Assert.Equal(["One", "Three", "Two"], (await ReadAsync(browser, archive)).Select(message => message.Subject).Order());

        foreach (var content in new[] { "", "%PDF-1.7\n1 0 obj: x", "PK\u0003\u0004 and no archive", "Just a line\r\nof text: here" })
        {
            using var refused = await SendAsync(browser, archive, Encoding.Latin1.GetBytes(content), 0);
            await refused.AssertProblemAsync(422, ProblemCodes.NoMessages);
        }

        // Nobody writes into the folders of somebody else, and nothing arrives among the drafts.
        var stranger = await TestUser.SignInAsync(server);
        using var other = stranger.OpenBrowser(server);
        using var foreign = await SendAsync(other, archive, Encoding.UTF8.GetBytes(first), 0);
        await foreign.AssertProblemAsync(404, ProblemCodes.NotFound);
        using var draft = await SendAsync(browser, await FindFolderAsync(browser, "drafts"), Encoding.UTF8.GetBytes(first), 0);
        Assert.Equal(HttpStatusCode.NotFound, draft.StatusCode);
    }

    private async Task<Guid> FindFolderAsync(HttpClient browser, string role) =>
        (await browser.GetFromJsonAsync("api/v1/folders", Contract.FolderListResponse, _token))!.Items.Single(folder => folder.Role == role).Id;

    private async Task<IReadOnlyList<MessageSummary>> ReadAsync(HttpClient browser, Guid folder)
    {
        using var response = await browser.PostAsJsonAsync("api/v1/messages/query", new(new([folder])), Contract.MessageQuery, _token);
        return [.. (await response.Content.ReadFromJsonAsync(Contract.MessageWindow, _token))!.Items.Select(row => row.Message)];
    }

    private Task<HttpResponseMessage> SendAsync(HttpClient browser, Guid folder, byte[] file, int start) =>
        browser.PostAsync($"api/v1/folders/{folder}/actions/import-messages?start={start}", new ByteArrayContent(file) { Headers = { ContentType = new("application/octet-stream") } }, _token);

    private async Task<ImportResponse> ImportAsync(HttpClient browser, Guid folder, byte[] file, int start = 0)
    {
        using var response = await SendAsync(browser, folder, file, start);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(_token));
        return (await response.Content.ReadFromJsonAsync(Contract.ImportResponse, _token))!;
    }
}
