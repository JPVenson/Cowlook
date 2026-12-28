using Cowlook.Contracts;

namespace Cowlook.Client.Core.Repositories;

public interface IMailRepository
{
    Task<IReadOnlyList<FolderSummary>> ListFoldersAsync(CancellationToken cancellationToken);

    Task<FolderSummary> CreateFolderAsync(FolderCreateRequest request, CancellationToken cancellationToken);

    Task<FolderSummary> ChangeFolderAsync(Guid id, FolderChangeRequest request, CancellationToken cancellationToken);

    Task DeleteFolderAsync(Guid id, Guid? parentId, CancellationToken cancellationToken);

    Task EmptyFolderAsync(Guid id, CancellationToken cancellationToken);

    Task MarkFolderReadAsync(Guid id, CancellationToken cancellationToken);

    Task<MessageWindow> QueryAsync(MessageQuery query, CancellationToken cancellationToken);

    Task<IReadOnlyList<MessageSummary>> ListAsync(IReadOnlyList<Guid> ids, CancellationToken cancellationToken);

    Task<MessageDetail> GetAsync(Guid id, CancellationToken cancellationToken);

    Task<MessageBody> GetBodyAsync(Guid id, bool showRemote, bool asText, CancellationToken cancellationToken);

    Task TrustSenderAsync(string address, CancellationToken cancellationToken);

    Task<ThreadResponse> GetThreadAsync(Guid id, CancellationToken cancellationToken);

    Task<MessageBatchResponse> ApplyAsync(MessageBatchRequest request, CancellationToken cancellationToken);
}
