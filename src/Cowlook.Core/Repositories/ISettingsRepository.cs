using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Repositories;

public interface ISettingsRepository
{
    /// <exception cref="ResourceNotFoundException">The principal no longer exists.</exception>
    Task<SettingsDto> GetAsync(PrincipalScope scope, CancellationToken cancellationToken);

    /// <summary>Adds the empty settings of a new principal.</summary>
    void Add(PrincipalScope scope, DateTimeOffset at);

    Task ReplaceAsync(PrincipalScope scope, SettingsDto settings, DateTimeOffset at, CancellationToken cancellationToken);
}
