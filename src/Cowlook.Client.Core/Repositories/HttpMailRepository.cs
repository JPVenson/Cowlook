using Cowlook.Contracts;

namespace Cowlook.Client.Core.Repositories;

public sealed class HttpMailRepository(ApiClient api) : IMailRepository
{
    private static readonly CowlookJsonContext Json = CowlookJsonContext.Default;

    public Task<FolderListResponse> GetFoldersAsync(CancellationToken cancellationToken) =>
        api.GetAsync(Routes.Folders, Json.FolderListResponse, cancellationToken);

    public Task<DemoWindow> QueryAsync(DemoQuery query, CancellationToken cancellationToken) =>
        api.SendAsync(HttpMethod.Post, Routes.DevelopmentMessages, query, Json.DemoQuery, Json.DemoWindow, cancellationToken);

    public Task<DemoMessageActionResult> ApplyAsync(DemoMessageAction action, CancellationToken cancellationToken) =>
        api.SendAsync(HttpMethod.Post, Routes.DevelopmentMessageActions, action, Json.DemoMessageAction,
            Json.DemoMessageActionResult, cancellationToken);

    public Task<DemoMessageActionResult> UndoAsync(DemoUndoAction action, CancellationToken cancellationToken) =>
        api.SendAsync(HttpMethod.Post, Routes.DevelopmentUndo, action, Json.DemoUndoAction,
            Json.DemoMessageActionResult, cancellationToken);
}
