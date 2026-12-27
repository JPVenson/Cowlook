using Cowlook.Contracts;

namespace Cowlook.Client.Core;

public interface IMailRepository
{
    Task<BootstrapResponse> BootstrapAsync(CancellationToken cancellationToken);
    Task<DemoWindow> QueryAsync(Guid principal, DemoQuery query, CancellationToken cancellationToken);
    Task<SettingsDocument> SaveAsync(Guid principal, ViewSettingsPatch patch, CancellationToken cancellationToken);
    Task SignOutAsync(Guid principal, CancellationToken cancellationToken);
    Task<DemoMessageActionResult> ApplyActionAsync(Guid principal, DemoMessageAction request, CancellationToken cancellationToken);
    Task<DemoMessageActionResult> UndoActionAsync(Guid principal, DemoUndoAction request, CancellationToken cancellationToken);
    Task<DemoFolders> GetFoldersAsync(Guid principal, CancellationToken cancellationToken);
}

public sealed class MailApiRepository(MailApi api) : IMailRepository
{
    public Task<BootstrapResponse> BootstrapAsync(CancellationToken cancellationToken) => api.BootstrapAsync(cancellationToken);
    public Task<DemoWindow> QueryAsync(Guid principal, DemoQuery query, CancellationToken cancellationToken) => api.QueryAsync(principal, query, cancellationToken);
    public Task<SettingsDocument> SaveAsync(Guid principal, ViewSettingsPatch patch, CancellationToken cancellationToken) => api.SaveAsync(principal, patch, cancellationToken);
    public Task SignOutAsync(Guid principal, CancellationToken cancellationToken) => api.SignOutAsync(principal, cancellationToken);
    public Task<DemoMessageActionResult> ApplyActionAsync(Guid principal, DemoMessageAction request, CancellationToken cancellationToken) => api.ApplyActionAsync(principal, request, cancellationToken);
    public Task<DemoMessageActionResult> UndoActionAsync(Guid principal, DemoUndoAction request, CancellationToken cancellationToken) => api.UndoActionAsync(principal, request, cancellationToken);
    public Task<DemoFolders> GetFoldersAsync(Guid principal, CancellationToken cancellationToken) => api.GetFoldersAsync(principal, cancellationToken);
}
