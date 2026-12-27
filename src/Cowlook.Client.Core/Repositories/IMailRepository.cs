using Cowlook.Contracts;

namespace Cowlook.Client.Core.Repositories;

public interface IMailRepository
{
    Task<FolderListResponse> GetFoldersAsync(CancellationToken cancellationToken);

    Task<DemoWindow> QueryAsync(DemoQuery query, CancellationToken cancellationToken);

    Task<DemoMessageActionResult> ApplyAsync(DemoMessageAction action, CancellationToken cancellationToken);

    Task<DemoMessageActionResult> UndoAsync(DemoUndoAction action, CancellationToken cancellationToken);
}
