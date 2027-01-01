using Cowlook.Contracts;

namespace Cowlook.Client.Core.Repositories;

public sealed class HttpMailRepository(ApiClient api) : IMailRepository
{
    public async Task<IReadOnlyList<FolderSummary>> ListFoldersAsync(CancellationToken cancellationToken) =>
        (await api.GetAsync(Routes.Folders, CowlookJsonContext.Default.FolderListResponse, cancellationToken)).Items;

    public Task<FolderSummary> CreateFolderAsync(FolderCreateRequest request, CancellationToken cancellationToken) => api.SendAsync(
        HttpMethod.Post, Routes.Folders, request, CowlookJsonContext.Default.FolderCreateRequest, CowlookJsonContext.Default.FolderSummary, cancellationToken);

    public Task<FolderSummary> ChangeFolderAsync(Guid id, FolderChangeRequest request, CancellationToken cancellationToken) => api.SendAsync(
        HttpMethod.Patch, $"{Routes.Folders}/{id}", request, CowlookJsonContext.Default.FolderChangeRequest, CowlookJsonContext.Default.FolderSummary, cancellationToken);

    public Task ArrangeFoldersAsync(FolderArrangeRequest request, CancellationToken cancellationToken) =>
        api.PostAsync(Routes.FolderOrder, request, CowlookJsonContext.Default.FolderArrangeRequest, cancellationToken);

    public Task DeleteFolderAsync(Guid id, Guid? parentId, CancellationToken cancellationToken) =>
        api.SendAsync(HttpMethod.Delete, $"{Routes.Folders}/{id}{(parentId is null ? "" : $"?parentId={parentId}")}", cancellationToken);

    public Task<ImportResponse> ImportAsync(Guid folderId, byte[] file, int start, CancellationToken cancellationToken) => api.SendAsync(HttpMethod.Post,
        $"{Routes.Folders}/{folderId}/{Routes.FolderImport}?start={start}", new ByteArrayContent(file) { Headers = { ContentType = new("application/octet-stream") } }, CowlookJsonContext.Default.ImportResponse, cancellationToken);

    public string GetExportAddress(Guid folderId) => $"/{Routes.ApiPrefix}/{Routes.Folders}/{folderId}/export";

    public Task<FolderExportCheck> CheckExportAsync(Guid folderId, CancellationToken cancellationToken) =>
        api.GetAsync($"{Routes.Folders}/{folderId}/{Routes.FolderExportCheck}", CowlookJsonContext.Default.FolderExportCheck, cancellationToken);

    public Task EmptyFolderAsync(Guid id, CancellationToken cancellationToken) =>
        api.SendAsync(HttpMethod.Post, $"{Routes.Folders}/{id}/{Routes.FolderEmpty}", cancellationToken);

    public Task<FolderActionResponse> MarkFolderReadAsync(Guid id, CancellationToken cancellationToken) =>
        api.SendAsync(HttpMethod.Post, $"{Routes.Folders}/{id}/{Routes.FolderMarkAllRead}", body: null, CowlookJsonContext.Default.FolderActionResponse, cancellationToken);

    public Task UndoMarkFolderReadAsync(Guid id, Guid undoId, CancellationToken cancellationToken) =>
        api.SendAsync(HttpMethod.Post, $"{Routes.Folders}/{id}/{Routes.FolderUndoMarkAllRead}?undoId={undoId}", cancellationToken);

    public Task<MailboxStorage> GetStorageAsync(Guid accountId, CancellationToken cancellationToken) =>
        api.GetAsync($"{Routes.Accounts}/{accountId}/{Routes.AccountStorage}", CowlookJsonContext.Default.MailboxStorage, cancellationToken);

    public Task<MessageWindow> QueryAsync(MessageQuery query, CancellationToken cancellationToken) => api.SendAsync(
        HttpMethod.Post, Routes.MessageWindow, query, CowlookJsonContext.Default.MessageQuery, CowlookJsonContext.Default.MessageWindow, cancellationToken);

    public async Task<IReadOnlyList<int?>> CountAsync(IReadOnlyList<MessageCountQuery> lists, CancellationToken cancellationToken) => (await api.SendAsync(
        HttpMethod.Post, Routes.MessageCount, new(lists), CowlookJsonContext.Default.MessageCountRequest, CowlookJsonContext.Default.MessageCounts, cancellationToken)).Counts;

    public async Task<IReadOnlyList<MessageSummary>> ListAsync(IReadOnlyList<Guid> ids, CancellationToken cancellationToken) => (await api.SendAsync(
        HttpMethod.Post, Routes.MessageList, new(ids), CowlookJsonContext.Default.MessageIdList, CowlookJsonContext.Default.MessageListResponse, cancellationToken)).Items;

    public Task<MessageDetail> GetAsync(Guid id, CancellationToken cancellationToken) =>
        api.GetAsync($"{Routes.Messages}/{id}", CowlookJsonContext.Default.MessageDetail, cancellationToken);

    public Task<MessageBody> GetBodyAsync(Guid id, bool showRemote, bool asText, CancellationToken cancellationToken) => api.GetAsync(
        $"{Routes.Messages}/{id}/{Routes.MessageBody}?remote={(showRemote ? "true" : "false")}&text={(asText ? "true" : "false")}",
        CowlookJsonContext.Default.MessageBody, cancellationToken);

    public async Task<IReadOnlyList<Category>> ListCategoriesAsync(CancellationToken cancellationToken) =>
        (await api.GetAsync(Routes.Categories, CowlookJsonContext.Default.CategoryList, cancellationToken)).Items;

    public async Task<IReadOnlyList<Category>> ReplaceCategoriesAsync(IReadOnlyList<Category> categories, CancellationToken cancellationToken) => (await api.SendAsync(
        HttpMethod.Put, Routes.Categories, new(categories), CowlookJsonContext.Default.CategoryList, CowlookJsonContext.Default.CategoryList, cancellationToken)).Items;

    public Task UnsubscribeAsync(Guid id, CancellationToken cancellationToken) =>
        api.SendAsync(HttpMethod.Post, $"{Routes.Messages}/{id}/{Routes.MessageUnsubscribe}", cancellationToken);

    public Task AnswerReceiptAsync(Guid id, ReceiptAnswer answer, CancellationToken cancellationToken) =>
        api.PostAsync($"{Routes.Messages}/{id}/{Routes.MessageReceipt}", answer, CowlookJsonContext.Default.ReceiptAnswer, cancellationToken);

    public async Task<IReadOnlyList<string>> ListTrustedSendersAsync(CancellationToken cancellationToken) =>
        [.. (await api.GetAsync(Routes.TrustedSenders, CowlookJsonContext.Default.TrustedSenderList, cancellationToken)).Items.Select(sender => sender.Address)];

    public Task DistrustSenderAsync(string address, CancellationToken cancellationToken) =>
        api.SendAsync(HttpMethod.Delete, $"{Routes.TrustedSenders}/{Uri.EscapeDataString(address)}", cancellationToken);

    public Task DistrustAllAsync(CancellationToken cancellationToken) => api.SendAsync(HttpMethod.Delete, Routes.TrustedSenders, cancellationToken);

    public Task TrustSenderAsync(string address, CancellationToken cancellationToken) => api.SendAsync(HttpMethod.Post, Routes.TrustedSenders,
        new(address), CowlookJsonContext.Default.TrustedSenderRequest, CowlookJsonContext.Default.TrustedSenderList, cancellationToken);

    public Task<ThreadResponse> GetThreadAsync(Guid id, CancellationToken cancellationToken) =>
        api.GetAsync($"{Routes.Threads}/{id}", CowlookJsonContext.Default.ThreadResponse, cancellationToken);

    public Task SynchroniseAsync(Guid accountId, CancellationToken cancellationToken) =>
        api.SendAsync(HttpMethod.Post, $"{Routes.Accounts}/{accountId}/{Routes.AccountSync}", cancellationToken);

    public Task<MessageHeaders> GetHeadersAsync(Guid id, CancellationToken cancellationToken) =>
        api.GetAsync($"{Routes.Messages}/{id}/{Routes.MessageHeaders}", CowlookJsonContext.Default.MessageHeaders, cancellationToken);

    public Task<AttachmentText> GetAttachmentTextAsync(Guid id, string partId, CancellationToken cancellationToken) =>
        api.GetAsync($"{Routes.Messages}/{id}/parts/{Uri.EscapeDataString(partId)}/{Routes.AttachmentText}", CowlookJsonContext.Default.AttachmentText, cancellationToken);

    public Task<AttachedContacts> GetAttachedContactsAsync(Guid id, string partId, CancellationToken cancellationToken) =>
        api.GetAsync($"{Routes.Messages}/{id}/parts/{Uri.EscapeDataString(partId)}/{Routes.AttachedContacts}", CowlookJsonContext.Default.AttachedContacts, cancellationToken);

    public Task<AttachedMessage> GetAttachedMessageAsync(Guid id, string partId, bool showRemote, CancellationToken cancellationToken) =>
        api.GetAsync($"{Routes.Messages}/{id}/parts/{Uri.EscapeDataString(partId)}/{Routes.AttachedMessage}?remote={(showRemote ? "true" : "false")}", CowlookJsonContext.Default.AttachedMessage, cancellationToken);

    public async Task<byte[]> GetAttachmentAsync(Guid id, string partId, CancellationToken cancellationToken)
    {
        using var response = await api.OpenAsync($"{Routes.Messages}/{id}/parts/{Uri.EscapeDataString(partId)}", cancellationToken);
        return await response.Content.ReadAsByteArrayAsync(cancellationToken);
    }

    public Task<MessageBatchResponse> ApplyAsync(MessageBatchRequest request, CancellationToken cancellationToken) => api.SendAsync(
        HttpMethod.Post, Routes.MessageBatch, request, CowlookJsonContext.Default.MessageBatchRequest, CowlookJsonContext.Default.MessageBatchResponse, cancellationToken);
}
