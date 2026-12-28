using Cowlook.Contracts;

namespace Cowlook.Client.Core.Repositories;

public sealed class HttpSettingsRepository(ApiClient api) : ISettingsRepository
{
    public Task<SettingsDocument> GetAsync(CancellationToken cancellationToken) =>
        api.GetAsync(Routes.Settings, CowlookJsonContext.Default.SettingsDocument, cancellationToken);

    public Task<SettingsDocument> SaveAsync(ViewSettingsPatch patch, CancellationToken cancellationToken) =>
        api.SendAsync(HttpMethod.Patch, Routes.Settings, patch, CowlookJsonContext.Default.ViewSettingsPatch,
            CowlookJsonContext.Default.SettingsDocument, cancellationToken);
}
