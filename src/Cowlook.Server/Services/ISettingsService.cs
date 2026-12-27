using Cowlook.Contracts;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Settings;

namespace Cowlook.Server.Services;

public interface ISettingsService
{
    Task<SettingsDocument> GetAsync(PrincipalScope scope, CancellationToken cancellationToken);

    /// <param name="ifMatch">ETags the caller accepts, <c>*</c> for any, or null for no condition.</param>
    Task<SettingsUpdate> UpdateAsync(PrincipalScope scope, SettingsPatch patch, IReadOnlyCollection<string>? ifMatch,
        CancellationToken cancellationToken);
}
