using System.Linq.Expressions;
using Cowlook.Core.Cryptography;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cowlook.Persistence.Repositories;

internal sealed class KeyRepository(CowlookDbContext database) : IKeyRepository
{
    private static readonly Expression<Func<KeyEntity, StoredKeyDto>> ToDto = row => new StoredKeyDto(row.Id, row.Kind, row.Fingerprint, row.Name, row.Addresses, row.Algorithm, row.Issuer,
        row.CreatedAt, row.ExpiresAt, row.PublicData, row.KeyIds, row.ProtectedSecret, row.IsConfirmed, row.AddedAt);

    public async Task<IReadOnlyList<StoredKeyDto>> ListAsync(PrincipalScope scope, CancellationToken cancellationToken) =>
        await Of(scope).OrderBy(row => row.ProtectedSecret == null).ThenBy(row => row.Name).ThenBy(row => row.AddedAt).Select(ToDto).ToArrayAsync(cancellationToken);

    public Task<StoredKeyDto?> FindByKeyIdAsync(PrincipalScope scope, long keyId, CancellationToken cancellationToken) =>
        Of(scope).Where(row => row.Kind == KeyKinds.OpenPgp && row.KeyIds.Contains(keyId)).OrderByDescending(row => row.IsConfirmed).Select(ToDto).FirstOrDefaultAsync(cancellationToken);

    public async Task PutAsync(PrincipalScope scope, StoredKeyDto key, CancellationToken cancellationToken)
    {
        var row = await Of(scope).AsTracking().SingleOrDefaultAsync(row => row.Fingerprint == key.Fingerprint, cancellationToken);
        if (row is null)
        {
            database.Keys.Add(row = new()
            {
                PrincipalId = scope.PrincipalId.Value, Id = key.Id, Kind = key.Kind, Fingerprint = key.Fingerprint, Name = key.Name, Addresses = [], Algorithm = key.Algorithm, CreatedAt = key.CreatedAt,
                PublicData = [], KeyIds = [], AddedAt = key.AddedAt.ToUniversalTime()
            });
        }

        (row.Name, row.Addresses, row.Algorithm, row.Issuer) = (key.Name, [.. key.Addresses], key.Algorithm, key.Issuer);
        (row.CreatedAt, row.ExpiresAt, row.PublicData, row.KeyIds) = (key.CreatedAt.ToUniversalTime(), key.ExpiresAt?.ToUniversalTime(), key.PublicData, [.. key.KeyIds]);

        // The public half of an own key can come once more, for example from a message. That is no reason to forget the secret one.
        (row.ProtectedSecret, row.IsConfirmed) = (key.ProtectedSecret ?? row.ProtectedSecret, key.IsConfirmed);
        await database.SaveChangesAsync(cancellationToken);
    }

    public Task DeleteAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken) => Of(scope).Where(row => row.Id == id).ExecuteDeleteAsync(cancellationToken);

    private IQueryable<KeyEntity> Of(PrincipalScope scope) => database.Keys.Where(row => row.PrincipalId == scope.PrincipalId.Value);
}
