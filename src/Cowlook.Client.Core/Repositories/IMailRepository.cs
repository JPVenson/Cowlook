using Cowlook.Contracts;

namespace Cowlook.Client.Core.Repositories;

public interface IMailRepository
{
    Task<IReadOnlyList<FolderSummary>> ListFoldersAsync(CancellationToken cancellationToken);

    Task<FolderSummary> CreateFolderAsync(FolderCreateRequest request, CancellationToken cancellationToken);

    Task<FolderSummary> ChangeFolderAsync(Guid id, FolderChangeRequest request, CancellationToken cancellationToken);

    Task ArrangeFoldersAsync(FolderArrangeRequest request, CancellationToken cancellationToken);

    Task DeleteFolderAsync(Guid id, Guid? parentId, CancellationToken cancellationToken);

    /// <param name="start">From the answer to the request before. 0 to begin.</param>
    Task<ImportResponse> ImportAsync(Guid folderId, byte[] file, int start, CancellationToken cancellationToken);

    /// <summary>Where the browser gets all messages of a folder as one file.</summary>
    string GetExportAddress(Guid folderId);
    Task<FolderExportCheck> CheckExportAsync(Guid folderId, CancellationToken cancellationToken);

    Task EmptyFolderAsync(Guid id, CancellationToken cancellationToken);

    Task<FolderActionResponse> MarkFolderReadAsync(Guid id, CancellationToken cancellationToken);

    /// <param name="undoId">From the answer of <see cref="MarkFolderReadAsync"/>.</param>
    Task UndoMarkFolderReadAsync(Guid id, Guid undoId, CancellationToken cancellationToken);

    Task SynchroniseAsync(Guid accountId, CancellationToken cancellationToken);

    Task<MailboxStorage> GetStorageAsync(Guid accountId, CancellationToken cancellationToken);

    Task<MessageWindow> QueryAsync(MessageQuery query, CancellationToken cancellationToken);

    /// <returns>One number for each list, or null where a folder is gone.</returns>
    Task<IReadOnlyList<int?>> CountAsync(IReadOnlyList<MessageCountQuery> lists, CancellationToken cancellationToken);

    Task<IReadOnlyList<MessageSummary>> ListAsync(IReadOnlyList<Guid> ids, CancellationToken cancellationToken);

    Task<MessageDetail> GetAsync(Guid id, CancellationToken cancellationToken);

    Task<MessageBody> GetBodyAsync(Guid id, bool showRemote, bool asText, CancellationToken cancellationToken);

    Task<MessageHeaders> GetHeadersAsync(Guid id, CancellationToken cancellationToken);

    Task<AttachmentText> GetAttachmentTextAsync(Guid id, string partId, CancellationToken cancellationToken);

    Task<AttachedContacts> GetAttachedContactsAsync(Guid id, string partId, CancellationToken cancellationToken);

    Task<AttachedMessage> GetAttachedMessageAsync(Guid id, string partId, bool showRemote, CancellationToken cancellationToken);

    Task<byte[]> GetAttachmentAsync(Guid id, string partId, CancellationToken cancellationToken);

    Task<IReadOnlyList<Category>> ListCategoriesAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<Category>> ReplaceCategoriesAsync(IReadOnlyList<Category> categories, CancellationToken cancellationToken);

    /// <summary>Leaves a mailing list whose messages allow it with one request.</summary>
    Task UnsubscribeAsync(Guid id, CancellationToken cancellationToken);

    Task AnswerReceiptAsync(Guid id, ReceiptAnswer answer, CancellationToken cancellationToken);

    Task<IReadOnlyList<string>> ListTrustedSendersAsync(CancellationToken cancellationToken);

    Task DistrustSenderAsync(string address, CancellationToken cancellationToken);

    Task DistrustAllAsync(CancellationToken cancellationToken);

    Task TrustSenderAsync(string address, CancellationToken cancellationToken);

    Task<ThreadResponse> GetThreadAsync(Guid id, CancellationToken cancellationToken);

    Task<MessageBatchResponse> ApplyAsync(MessageBatchRequest request, CancellationToken cancellationToken);
}
