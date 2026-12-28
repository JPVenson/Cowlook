using System.Linq.Expressions;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cowlook.Persistence.Repositories;

internal sealed class PrincipalRepository(CowlookDbContext database) : IPrincipalRepository
{
    private static readonly Expression<Func<PrincipalEntity, PrincipalDto>> ToDto = row =>
        new PrincipalDto(new PrincipalId(row.Id), row.BackEndId, row.Subject, row.DisplayName, row.CreatedAt, row.MailboxCreatedAt);

    public Task<PrincipalDto?> FindByIdentityAsync(string backEndId, string subject, CancellationToken cancellationToken) =>
        database.Principals.Unscoped("who is signing in")
            .Where(row => row.BackEndId == backEndId && row.Subject == subject)
            .Select(ToDto).SingleOrDefaultAsync(cancellationToken);

    public async Task<PrincipalDto> GetAsync(PrincipalScope scope, CancellationToken cancellationToken) =>
        await database.Principals.Where(row => row.Id == scope.PrincipalId.Value)
            .Select(ToDto).SingleOrDefaultAsync(cancellationToken) ?? throw new ResourceNotFoundException("principal");

    public void Add(PrincipalDto principal) => database.Principals.Add(new PrincipalEntity
    {
        Id = principal.Id.Value,
        BackEndId = principal.BackEndId,
        Subject = principal.Subject,
        DisplayName = principal.DisplayName,
        CreatedAt = principal.CreatedAt,
        LastSignInAt = principal.CreatedAt,
        MailboxCreatedAt = principal.MailboxCreatedAt
    });

    public Task DeleteAsync(PrincipalScope scope, CancellationToken cancellationToken) =>
        database.Principals.Where(row => row.Id == scope.PrincipalId.Value).ExecuteDeleteAsync(cancellationToken);

    public Task RecordSignInAsync(PrincipalScope scope, DateTimeOffset at, CancellationToken cancellationToken) =>
        database.Principals.Where(row => row.Id == scope.PrincipalId.Value)
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.LastSignInAt, at), cancellationToken);
}
