using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cowlook.Persistence.Repositories;

internal sealed class SignaturePictureRepository(CowlookDbContext database) : ISignaturePictureRepository
{
    public async Task<IReadOnlySet<Guid>> ListAsync(PrincipalScope scope, CancellationToken cancellationToken) =>
        await Of(scope).Select(row => row.Id).ToHashSetAsync(cancellationToken);

    public Task<SignaturePictureDto?> FindAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken) =>
        Of(scope).Where(row => row.Id == id).Select(row => new SignaturePictureDto(row.Id, row.MediaType, row.Content, row.AddedAt)).SingleOrDefaultAsync(cancellationToken);

    public async Task AddAsync(PrincipalScope scope, SignaturePictureDto picture, CancellationToken cancellationToken)
    {
        database.SignaturePictures.Add(new() { PrincipalId = scope.PrincipalId.Value, Id = picture.Id, MediaType = picture.MediaType, Content = picture.Content, AddedAt = picture.AddedAt });
        await database.SaveChangesAsync(cancellationToken);
    }

    private IQueryable<SignaturePictureEntity> Of(PrincipalScope scope) => database.SignaturePictures.Where(row => row.PrincipalId == scope.PrincipalId.Value);
}
