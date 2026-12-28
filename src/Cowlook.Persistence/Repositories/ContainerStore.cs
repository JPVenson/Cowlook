using Cowlook.Core.Identifiers;
using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cowlook.Persistence.Repositories;

/// <summary>The durable ids of calendars and address books.</summary>
internal sealed class ContainerStore(CowlookDbContext database, AccountScope scope, string kind)
{
    /// <summary>
    /// Finds or stages a container for each key. Those that are not listed any more keep their id for the case that they come back.
    /// </summary>
    /// <param name="chosenIds">Ids for new ones, by key.</param>
    public async Task<Dictionary<string, ContainerEntity>> MatchAsync(
        IReadOnlyList<string> keys, IReadOnlyDictionary<string, Guid> chosenIds, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var known = await database.Containers
            .Where(row => row.AccountId == scope.AccountId.Value && row.Account!.PrincipalId == scope.PrincipalId.Value && row.Kind == kind)
            .AsTracking().ToDictionaryAsync(row => row.RemoteKey, StringComparer.Ordinal, cancellationToken);
        var used = known.Values.Select(container => container.Id).ToHashSet();
        var result = new Dictionary<string, ContainerEntity>(StringComparer.Ordinal);
        foreach (var key in keys)
        {
            if (!known.Remove(key, out var container))
            {
                container = new()
                {
                    AccountId = scope.AccountId.Value, Id = chosenIds.TryGetValue(key, out var chosen) && used.Add(chosen) ? chosen : Guid.CreateVersion7(),
                    Kind = kind, RemoteKey = key, CreatedAt = now
                };
                database.Containers.Add(container);
            }

            container.MissingSince = null;
            result.Add(key, container);
        }

        foreach (var missing in known.Values)
        {
            missing.MissingSince ??= now;
            missing.Role = null;
        }

        return result;
    }
}
