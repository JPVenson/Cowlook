using System.Net.Http.Json;
using Cowlook.Contracts;

namespace Cowlook.Client.Core;

public sealed partial class MailApi
{
    internal async Task<DemoMessageActionResult> ApplyActionAsync(Guid principal, DemoMessageAction request, CancellationToken cancellationToken)
    {
        return await ReadAsync(HttpMethod.Post, DemoMessageAction.Route, principal,
            JsonContent.Create(request, ApiJson.Default.DemoMessageAction), ApiJson.Default.DemoMessageActionResult,
            cancellationToken);
    }

    internal Task<DemoMessageActionResult> UndoActionAsync(Guid principal, DemoUndoAction request,
        CancellationToken cancellationToken) =>
        ReadAsync(HttpMethod.Post, DemoUndoAction.Route, principal,
            JsonContent.Create(request, ApiJson.Default.DemoUndoAction), ApiJson.Default.DemoMessageActionResult,
            cancellationToken);

    internal Task<DemoFolders> GetFoldersAsync(Guid principal, CancellationToken cancellationToken) =>
        ReadAsync(HttpMethod.Get, Routes.Folders, principal, null, ApiJson.Default.DemoFolders, cancellationToken);
}
