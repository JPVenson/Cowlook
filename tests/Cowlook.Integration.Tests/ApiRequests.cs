using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using System.Text.Json.Serialization.Metadata;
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
        ["getDrafts"] = new("GET drafts"),
        ["postDrafts"] = new("""POST drafts {"mode":"reply","messageId":"{messageId}"}""", Ok),
        ["getDraft"] = new("GET drafts/{draftId}"),
        ["putDraft"] = new("""PUT drafts/{draftId} {"from":{"name":null,"address":"me@example.test"},"to":[],"cc":[],"bcc":[],"subject":"Changed","html":"<p>x</p>"}""", Ok),
        ["deleteDraft"] = new("DELETE drafts/{draftId}", HttpStatusCode.NoContent, IgnoresUnknown: true),
        ["postDraftAttachments"] = new("POST drafts/{draftId}/attachments?name=a.txt&inline=false hello", Ok, IsFile: true),
        ["deleteDraftAttachment"] = new("DELETE drafts/{draftId}/attachments/{attachmentId}", HttpStatusCode.NoContent, IgnoresUnknown: true),
        ["postDraftStoreCopy"] = new("POST drafts/{draftId}/actions/store-copy", HttpStatusCode.NoContent, IgnoresUnknown: true),
        ["postDraftSend"] = new("""POST drafts/{writtenDraftId}/actions/send {"etag":"\"2\"","undoSeconds":60}""", Ok),
        ["getOutbox"] = new("GET outbox"),
        ["postOutboxCancel"] = new("POST outbox/{operationId}/actions/cancel", Ok),
        ["postOutboxResolve"] = new("""POST outbox/{unknownOperationId}/actions/resolve {"decision":"returnToDraft"}""", HttpStatusCode.Conflict),
        ["getSenders"] = new("GET senders"),
        ["postSenderCheck"] = new("""POST senders/actions/check {"accountId":"{accountId}","address":"other@example.test"}""", Ok),
        ["putIdentities"] = new("""PUT identities {"id":"{identityId}","accountId":"{accountId}","address":"alias@example.test","displayName":"New","signatureForNew":"{signatureId}","signatureForReply":"{signatureId}"}""", Ok, IgnoresUnknown: true),
        ["deleteIdentity"] = new("DELETE identities/{identityId}", Ok, IgnoresUnknown: true),
        ["putSignatures"] = new("""PUT signatures {"id":"{signatureId}","accountId":"{accountId}","name":"New","html":"<p>New</p>"}""", Ok, IgnoresUnknown: true),
        ["deleteSignature"] = new("DELETE signatures/{signatureId}", Ok, IgnoresUnknown: true),
        ["getPeople"] = new("GET people?q=ben"),
        ["deletePerson"] = new("DELETE people/ben@example.org", HttpStatusCode.NoContent),
        ["getTrustedSenders"] = new("GET trusted-senders"),
        ["postTrustedSenders"] = new("""POST trusted-senders {"address":"ben@example.org"}""", Ok),
        ["deleteTrustedSender"] = new("DELETE trusted-senders/ben@example.org", Ok),
        ["getRules"] = new("GET accounts/{accountId}/rules"),
        ["putRules"] = new("""
            PUT accounts/{accountId}/rules {"items":[{"name":"New","enabled":true,"match":"all","conditions":[{"type":"all"}],"exceptions":[],"actions":[{"type":"moveToFolder","folderId":"{folderId}"}],"stopProcessing":true}]}
            """, Ok, IfMatch: "*", ValidatedId: "folderId"),
        ["getRuleScript"] = new("GET accounts/{accountId}/rules/script", Refusal: HttpStatusCode.NotFound),
        ["postRuleTakeOver"] = new("""POST accounts/{accountId}/rules/actions/take-over {"scriptRevision":"none"}""", HttpStatusCode.PreconditionFailed),
        ["postRuleRelease"] = new("POST accounts/{accountId}/rules/actions/release", IfMatch: "*", Refusal: HttpStatusCode.NotFound),
        ["postRuleRestore"] = new("POST accounts/{accountId}/rules/actions/restore", IfMatch: "*", Refusal: HttpStatusCode.NotFound),
        ["getAutomaticReply"] = new("GET accounts/{accountId}/auto-reply"),
        ["putAutomaticReply"] = new("""PUT accounts/{accountId}/auto-reply {"mode":"alwaysEnabled","text":"Away"}""", Ok, IfMatch: "*"),
        ["getForwarding"] = new("GET accounts/{accountId}/forwarding"),
        ["putForwarding"] = new("""PUT accounts/{accountId}/forwarding {"enabled":true,"addresses":["else@example.org"]}""", Ok, IfMatch: "*"),
        ["getThread"] = new("GET threads/{threadId}"),
        ["postMessageBatch"] = new("""POST messages/batch {"target":{"messageIds":["{messageId}"],"sourceFolderId":"{inboxId}"},"action":{"type":"archive"}}""", Ok, IgnoresUnknown: true)
    };

    public static IEnumerable<string> IdsOf(ApiRequest request) => Placeholder().Matches(request.Text).Select(match => match.Groups[1].Value).Distinct();

    public static HttpRequestMessage Create(ApiRequest request, Func<string, Guid> idOf)
    {
        var parts = Placeholder().Replace(request.Text, match => idOf(match.Groups[1].Value).ToString()).Split(' ', 3);
        var message = new HttpRequestMessage(new(parts[0]), $"{Routes.ApiPrefix}/{parts[1]}")
        {
            Content = parts.Length != 3 ? null : request.IsFile ? new ByteArrayContent(System.Text.Encoding.UTF8.GetBytes(parts[2])) : HttpAssertions.Json(parts[2])
        };
        if (request.IfMatch is not null)
        {
            message.Headers.TryAddWithoutValidation("If-Match", request.IfMatch);
        }

        return message;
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
        var draft = await CreateDraftAsync();
        using var file = new ByteArrayContent([1, 2, 3]);
        var attachment = await ReadAsync(browser.PostAsync($"api/v1/drafts/{draft.Id}/attachments?name=own.bin&inline=false", file, token), CowlookJsonContext.Default.DraftAttachment);
        var waiting = await SendAsync(await SaveAsync("ann@example.org"), undoSeconds: 60);
        var unknown = await SendAsync(await SaveAsync("ann@broken.test"), undoSeconds: 0);
        for (var attempt = 0; attempt < 100 && unknown.State != "unknown"; attempt++)
        {
            await Task.Delay(100, token);
            unknown = (await browser.GetFromJsonAsync("api/v1/outbox", CowlookJsonContext.Default.OutboxList, token))!.Items.Single(item => item.Id == unknown.Id);
        }

        await ReadAsync(browser.PutAsJsonAsync("api/v1/signatures", new(null, inbox.AccountId, "Own", "<p>Own</p>"), CowlookJsonContext.Default.SignatureRequest, token), CowlookJsonContext.Default.SenderOptions);
        var options = await ReadAsync(browser.PutAsJsonAsync("api/v1/identities", new(null, inbox.AccountId, "alias@example.test"), CowlookJsonContext.Default.IdentityRequest, token), CowlookJsonContext.Default.SenderOptions);
        return new()
        {
            ["accountId"] = inbox.AccountId,
            ["inboxId"] = inbox.Id,
            ["parentId"] = folders.Single(folder => folder.Role == "archive").Id,
            ["folderId"] = own.Id,
            ["messageId"] = message.Id,
            ["draftId"] = draft.Id,
            ["writtenDraftId"] = (await SaveAsync("ann@example.org")).Id,
            ["attachmentId"] = attachment.Id,
            ["operationId"] = waiting.Id,
            ["unknownOperationId"] = unknown.Id,
            ["identityId"] = options.Identities.Single(identity => identity.Origin == "user").Id!.Value,
            ["signatureId"] = options.Signatures[0].Id,
            ["threadId"] = message.ThreadId
        };

        Task<Draft> CreateDraftAsync() => ReadAsync(browser.PostAsJsonAsync("api/v1/drafts", new("new"), CowlookJsonContext.Default.DraftSeed, token), CowlookJsonContext.Default.Draft);

        async Task<Draft> SaveAsync(string recipient)
        {
            var created = await CreateDraftAsync();
            return await ReadAsync(browser.PutAsJsonAsync($"api/v1/drafts/{created.Id}", new(created.From, [new(null, recipient)], [], [], "Own", ""), CowlookJsonContext.Default.DraftContent, token), CowlookJsonContext.Default.Draft);
        }

        Task<OutboxItem> SendAsync(Draft written, int undoSeconds) => ReadAsync(
            browser.PostAsJsonAsync($"api/v1/drafts/{written.Id}/actions/send", new(written.Etag, undoSeconds), CowlookJsonContext.Default.SendRequest, token), CowlookJsonContext.Default.OutboxItem);
    }

    private static async Task<T> ReadAsync<T>(Task<HttpResponseMessage> request, JsonTypeInfo<T> type)
    {
        using var response = await request;
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return (await response.Content.ReadFromJsonAsync(type, TestContext.Current.CancellationToken))!;
    }

    [GeneratedRegex(@"\{([a-zA-Z]+Id)\}")]
    private static partial Regex Placeholder();

    [GeneratedRegex(@"\{[^}]+\}")]
    private static partial Regex AnyPlaceholder();
}
