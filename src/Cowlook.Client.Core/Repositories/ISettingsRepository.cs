using Cowlook.Contracts;

namespace Cowlook.Client.Core.Repositories;

public interface ISettingsRepository
{
    Task<SettingsDocument> GetAsync(CancellationToken cancellationToken);

    /// <returns>The whole document as the server stored it.</returns>
    Task<SettingsDocument> SaveAsync(ViewSettingsPatch patch, CancellationToken cancellationToken);
}
