using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cowlook.Persistence.Repositories;

internal sealed class SettingsRepository(CowlookDbContext database) : ISettingsRepository
{
    public async Task<SettingsDto> GetAsync(PrincipalScope scope, CancellationToken cancellationToken)
    {
        var row = await database.UserSettings.AsNoTracking()
            .SingleOrDefaultAsync(row => row.PrincipalId == scope.PrincipalId.Value, cancellationToken)
            ?? throw new ResourceNotFoundException("principal");
        return new(row.UpdatedChange, row.Values);
    }

    public void Add(PrincipalScope scope, DateTimeOffset at) => database.UserSettings.Add(new UserSettingsEntity
    {
        PrincipalId = scope.PrincipalId.Value,
        UpdatedAt = at
    });

    public async Task ReplaceAsync(
        PrincipalScope scope, SettingsDto settings, DateTimeOffset at, CancellationToken cancellationToken)
    {
        var row = await database.UserSettings
            .SingleOrDefaultAsync(row => row.PrincipalId == scope.PrincipalId.Value, cancellationToken)
            ?? throw new ResourceNotFoundException("principal");
        row.Values = new Dictionary<string, string>(settings.ExplicitValues, StringComparer.Ordinal);
        row.UpdatedChange = settings.Version;
        row.UpdatedAt = at;
    }
}
