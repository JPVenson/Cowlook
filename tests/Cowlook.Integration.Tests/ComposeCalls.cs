using System.Net.Http.Json;
using System.Text.Json.Serialization.Metadata;
using Cowlook.Contracts;
using Cowlook.Core.Repositories;
using Xunit;

namespace Cowlook.Integration.Tests;

/// <summary>What a browser asks for while somebody writes.</summary>
internal static class ComposeCalls
{
    public static DraftContent ContentOf(Draft draft) => new(draft.From, draft.To, draft.Cc, draft.Bcc, draft.Subject, draft.Html, draft.Importance, draft.IsPlainText, draft.RequestsReceipt);

    public static async Task<Draft> WriteAsync(HttpClient browser, string from, string to)
    {
        var draft = await CreateAsync(browser, new("new"));
        return await SaveAsync(browser, draft, new(new(null, from), [new(null, to)], [], [], "Test", "<p>Hello</p>"));
    }

    public static async Task<Draft> CreateAsync(HttpClient browser, DraftSeed seed)
    {
        using var response = await browser.PostAsJsonAsync("api/v1/drafts", seed, CowlookJsonContext.Default.DraftSeed, TestContext.Current.CancellationToken);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return (await response.Content.ReadFromJsonAsync(CowlookJsonContext.Default.Draft, TestContext.Current.CancellationToken))!;
    }

    public static async Task<Draft> SaveAsync(HttpClient browser, Draft draft, DraftContent content)
    {
        using var response = await browser.PutAsJsonAsync($"api/v1/drafts/{draft.Id}", content, CowlookJsonContext.Default.DraftContent, TestContext.Current.CancellationToken);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return (await response.Content.ReadFromJsonAsync(CowlookJsonContext.Default.Draft, TestContext.Current.CancellationToken))!;
    }

    public static async Task<DraftAttachment> UploadAsync(HttpClient browser, Guid draft, string name, string type, byte[] content, bool inline = false)
    {
        using var body = new ByteArrayContent(content) { Headers = { ContentType = new(type) } };
        using var response = await browser.PostAsync($"api/v1/drafts/{draft}/attachments?name={Uri.EscapeDataString(name)}&inline={(inline ? "true" : "false")}", body, TestContext.Current.CancellationToken);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return (await response.Content.ReadFromJsonAsync(CowlookJsonContext.Default.DraftAttachment, TestContext.Current.CancellationToken))!;
    }

    public static async Task<OutboxItem> SendAsync(HttpClient browser, Draft draft, int undoSeconds = 0)
    {
        using var response = await browser.PostAsJsonAsync($"api/v1/drafts/{draft.Id}/actions/send", new(draft.Etag, undoSeconds), CowlookJsonContext.Default.SendRequest, TestContext.Current.CancellationToken);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return (await response.Content.ReadFromJsonAsync(CowlookJsonContext.Default.OutboxItem, TestContext.Current.CancellationToken))!;
    }

    public static async Task<OutboxItem> WaitAsync(HttpClient browser, Guid id, string state)
    {
        for (var attempt = 0; ; attempt++)
        {
            var item = (await GetAsync(browser, "outbox", CowlookJsonContext.Default.OutboxList)).Items.Single(item => item.Id == id);
            if (item.State == state)
            {
                return item;
            }

            Assert.True(attempt < 300 && item.State is SendStates.Scheduled or SendStates.Running, $"The message is {item.State} because of {item.Problem}: {item.Detail}");
            await Task.Delay(100, TestContext.Current.CancellationToken);
        }
    }

    public static async Task<MessageSummary> FindFirstAsync(HttpClient browser, string role)
    {
        var folder = (await GetAsync(browser, "folders", CowlookJsonContext.Default.FolderListResponse)).Items.Single(folder => folder.Role == role);
        using var response = await browser.PostAsJsonAsync("api/v1/messages/query", new MessageQuery(new([folder.Id])), CowlookJsonContext.Default.MessageQuery, TestContext.Current.CancellationToken);
        return (await response.Content.ReadFromJsonAsync(CowlookJsonContext.Default.MessageWindow, TestContext.Current.CancellationToken))!.Items[0].Message;
    }

    public static async Task<T> GetAsync<T>(HttpClient browser, string path, JsonTypeInfo<T> type) => (await browser.GetFromJsonAsync($"api/v1/{path}", type, TestContext.Current.CancellationToken))!;

    public static async Task<T> PostAsync<T>(HttpClient browser, string path, JsonTypeInfo<T> type)
    {
        using var response = await browser.PostAsync($"api/v1/{path}", null, TestContext.Current.CancellationToken);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return (await response.Content.ReadFromJsonAsync(type, TestContext.Current.CancellationToken))!;
    }
}
