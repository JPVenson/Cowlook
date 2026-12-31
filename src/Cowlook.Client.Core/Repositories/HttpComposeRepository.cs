using System.Net.Http.Json;
using Cowlook.Client.Core.Services;
using Cowlook.Contracts;

namespace Cowlook.Client.Core.Repositories;

public sealed class HttpComposeRepository(ApiClient api) : IComposeRepository
{
    public async Task<IReadOnlyList<Draft>> ListOnlyHereAsync(CancellationToken cancellationToken) =>
        (await api.GetAsync($"{Routes.Drafts}?onlyHere=true", CowlookJsonContext.Default.DraftList, cancellationToken)).Items;

    public Task<Draft> CreateAsync(DraftSeed seed, CancellationToken cancellationToken) =>
        api.SendAsync(HttpMethod.Post, Routes.Drafts, seed, CowlookJsonContext.Default.DraftSeed, CowlookJsonContext.Default.Draft, cancellationToken);

    public Task<Draft> GetAsync(Guid id, CancellationToken cancellationToken) =>
        api.GetAsync($"{Routes.Drafts}/{id}", CowlookJsonContext.Default.Draft, cancellationToken);

    public Task<Draft> SaveAsync(Guid id, DraftContent content, string? etag, CancellationToken cancellationToken) => api.SendAsync(
        HttpMethod.Put, $"{Routes.Drafts}/{id}", JsonContent.Create(content, CowlookJsonContext.Default.DraftContent), CowlookJsonContext.Default.Draft, cancellationToken, etag);

    public Task<CleanedText> CleanAsync(TextCleanRequest request, CancellationToken cancellationToken) =>
        api.SendAsync(HttpMethod.Post, Routes.TextClean, request, CowlookJsonContext.Default.TextCleanRequest, CowlookJsonContext.Default.CleanedText, cancellationToken);

    public Task<TextPictures> ShowPicturesAsync(TextPicturesRequest request, CancellationToken cancellationToken) =>
        api.SendAsync(HttpMethod.Post, Routes.TextPictures, request, CowlookJsonContext.Default.TextPicturesRequest, CowlookJsonContext.Default.TextPictures, cancellationToken);

    public Task DeleteAsync(Guid id, CancellationToken cancellationToken) => api.SendAsync(HttpMethod.Delete, $"{Routes.Drafts}/{id}", cancellationToken);

    public Task StoreCopyAsync(Guid id, CancellationToken cancellationToken) =>
        api.SendAsync(HttpMethod.Post, $"{Routes.Drafts}/{id}/{Routes.DraftStoreCopy}", cancellationToken);

    public UploadTarget GetUploadTarget(Guid id, string name, bool isInline) => api.CreateUploadTarget(
        $"{Routes.Drafts}/{id}/{Routes.DraftAttachments}?name={Uri.EscapeDataString(name)}&inline={(isInline ? "true" : "false")}");

    public async Task<IReadOnlyList<DraftAttachment>> AttachMessagesAsync(Guid id, IReadOnlyList<Guid> messageIds, CancellationToken cancellationToken) => (await api.SendAsync(
        HttpMethod.Post, $"{Routes.Drafts}/{id}/{Routes.DraftAttachMessages}", new(messageIds), CowlookJsonContext.Default.DraftMessagesRequest, CowlookJsonContext.Default.DraftAttachmentList, cancellationToken)).Items;

    public Task DeleteAttachmentAsync(Guid id, Guid attachmentId, CancellationToken cancellationToken) =>
        api.SendAsync(HttpMethod.Delete, $"{Routes.Drafts}/{id}/{Routes.DraftAttachments}/{attachmentId}", cancellationToken);

    public Task<OutboxItem> SendAsync(Guid id, SendRequest request, CancellationToken cancellationToken) => api.SendAsync(
        HttpMethod.Post, $"{Routes.Drafts}/{id}/{Routes.DraftSend}", request, CowlookJsonContext.Default.SendRequest, CowlookJsonContext.Default.OutboxItem, cancellationToken);

    public async Task<IReadOnlyList<OutboxItem>> ListOutboxAsync(CancellationToken cancellationToken) =>
        (await api.GetAsync(Routes.Outbox, CowlookJsonContext.Default.OutboxList, cancellationToken)).Items;

    public Task<OutboxItem> CancelAsync(Guid operationId, CancellationToken cancellationToken) =>
        api.SendAsync(HttpMethod.Post, $"{Routes.Outbox}/{operationId}/{Routes.OutboxCancel}", body: null, CowlookJsonContext.Default.OutboxItem, cancellationToken);

    public Task<OutboxItem> ResolveAsync(Guid operationId, string decision, CancellationToken cancellationToken) => api.SendAsync(HttpMethod.Post,
        $"{Routes.Outbox}/{operationId}/{Routes.OutboxResolve}", new(decision), CowlookJsonContext.Default.OutboxDecision, CowlookJsonContext.Default.OutboxItem, cancellationToken);

    public Task<OutboxItem> RescheduleAsync(Guid operationId, DateTimeOffset? sendAt, CancellationToken cancellationToken) => api.SendAsync(HttpMethod.Post,
        $"{Routes.Outbox}/{operationId}/{Routes.OutboxReschedule}", new(sendAt?.ToUniversalTime()), CowlookJsonContext.Default.OutboxReschedule, CowlookJsonContext.Default.OutboxItem, cancellationToken);

    public Task<OutboxItem> StoreSentCopyAsync(Guid operationId, CancellationToken cancellationToken) =>
        api.SendAsync(HttpMethod.Post, $"{Routes.Outbox}/{operationId}/{Routes.OutboxStoreCopy}", body: null, CowlookJsonContext.Default.OutboxItem, cancellationToken);

    public string GetMessageAddress(Guid operationId) => $"/{Routes.ApiPrefix}/{Routes.Outbox}/{operationId}/message";
}
