using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using Cowlook.Contracts;
using Xunit;

namespace Cowlook.Integration.Tests;

/// <summary>One request for every operation of the API. A new operation fails the contract tests until it has one.</summary>
internal static partial class ApiRequests
{
    private const HttpStatusCode Ok = HttpStatusCode.OK;

    public static readonly IReadOnlyDictionary<string, ApiRequest> All = new Dictionary<string, ApiRequest>
    {
        ["getBootstrap"] = new("GET bootstrap"),
        ["getSession"] = new("GET session"),
        ["getAccounts"] = new("GET accounts"),
        ["getStates"] = new("GET states"),
        ["getStream"] = new("GET stream"),
        ["getSettings"] = new("GET settings"),
        ["patchSettings"] = new("""PATCH settings {"appearance":{"theme":"dark"},"mail":{"list":{"density":"compact"}}}""", Ok),
        ["postSignOut"] = new("POST session/sign-out", HttpStatusCode.Unauthorized),
        ["postEndAllSessions"] = new("POST sessions/actions/end-all", HttpStatusCode.Unauthorized, IsSessionOver: true),
        ["postClientErrors"] = new("POST diagnostics/client-errors {}", HttpStatusCode.NoContent),
        ["getFolders"] = new("GET folders?accountId={accountId}"),
        ["postFolders"] = new("""POST folders {"accountId":"{accountId}","parentId":"{parentId}","name":"New"}""", Ok),
        ["patchFolder"] = new("""PATCH folders/{folderId} {"name":"Renamed","parentId":"{parentId}"}""", Ok),
        ["deleteFolder"] = new("DELETE folders/{folderId}?parentId={parentId}", HttpStatusCode.NoContent, IgnoresUnknown: true),
        ["postFolderEmpty"] = new("POST folders/{inboxId}/actions/empty", Ok),
        ["postFolderMarkAllRead"] = new("POST folders/{inboxId}/actions/mark-all-read", Ok),
        ["postMessageWindow"] = new("""POST messages/query {"scope":{"folderIds":["{inboxId}"]}}"""),
        ["postMessageList"] = new("""POST messages/get {"ids":["{messageId}"]}""", IgnoresUnknown: true),
        ["getMessage"] = new("GET messages/{messageId}"),
        ["getMessageBody"] = new("GET messages/{messageId}/body"),
        ["getTrustedSenders"] = new("GET trusted-senders"),
        ["postTrustedSenders"] = new("""POST trusted-senders {"address":"ben@example.org"}""", Ok),
        ["deleteTrustedSender"] = new("DELETE trusted-senders/ben@example.org", Ok),
        ["getThread"] = new("GET threads/{threadId}"),
        ["postMessageBatch"] = new("""POST messages/batch {"target":{"messageIds":["{messageId}"],"sourceFolderId":"{inboxId}"},"action":{"type":"archive"}}""", Ok, IgnoresUnknown: true)
    };

    public static IEnumerable<string> IdsOf(ApiRequest request) => Placeholder().Matches(request.Text).Select(match => match.Groups[1].Value).Distinct();

    public static HttpRequestMessage Create(ApiRequest request, Func<string, Guid> idOf)
    {
        var parts = Placeholder().Replace(request.Text, match => idOf(match.Groups[1].Value).ToString()).Split(' ', 3);
        return new(new(parts[0]), $"{Routes.ApiPrefix}/{parts[1]}") { Content = parts.Length == 3 ? HttpAssertions.Json(parts[2]) : null };
    }

    public static string FillPath(string path) => AnyPlaceholder().Replace(path, _ => Guid.CreateVersion7().ToString());

    /// <summary>Ids that belong to the user of a browser, by the name requests give them.</summary>
    public static async Task<Dictionary<string, Guid>> ReadIdsAsync(HttpClient browser)
    {
        var token = TestContext.Current.CancellationToken;
        var folders = (await browser.GetFromJsonAsync("api/v1/folders", CowlookJsonContext.Default.FolderListResponse, token))!.Items;
        var inbox = folders.Single(folder => folder.Role == "inbox");
        using var created = await browser.PostAsJsonAsync("api/v1/folders", new(inbox.AccountId, folders.Single(folder => folder.Role == "archive").Id, "Own"), CowlookJsonContext.Default.FolderCreateRequest, token);
        created.EnsureSuccessStatusCode();
        var own = (await created.Content.ReadFromJsonAsync(CowlookJsonContext.Default.FolderSummary, token))!;
        using var response = await browser.PostAsJsonAsync($"{Routes.ApiPrefix}/{Routes.MessageWindow}", new MessageQuery(new([inbox.Id])), CowlookJsonContext.Default.MessageQuery, token);
        var message = (await response.Content.ReadFromJsonAsync(CowlookJsonContext.Default.MessageWindow, token))!.Items[0].Message;
        return new()
        {
            ["accountId"] = inbox.AccountId,
            ["inboxId"] = inbox.Id,
            ["parentId"] = folders.Single(folder => folder.Role == "archive").Id,
            ["folderId"] = own.Id,
            ["messageId"] = message.Id,
            ["threadId"] = message.ThreadId
        };
    }

    [GeneratedRegex(@"\{([a-zA-Z]+Id)\}")]
    private static partial Regex Placeholder();

    [GeneratedRegex(@"\{[^}]+\}")]
    private static partial Regex AnyPlaceholder();
}
