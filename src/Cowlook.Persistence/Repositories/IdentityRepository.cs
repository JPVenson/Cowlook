using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cowlook.Persistence.Repositories;

internal sealed class IdentityRepository(CowlookDbContext database) : IIdentityRepository
{
    public async Task<IReadOnlyList<IdentityDto>> ListAsync(PrincipalScope scope, CancellationToken cancellationToken) =>
        await InScope(scope).OrderByDescending(row => row.IsDefault).ThenBy(row => row.Address)
            .Select(row => new IdentityDto(row.Id, new AccountId(row.AccountId), row.Address, row.DisplayName, row.ReplyTo, row.Origin, row.IsDefault,
                row.SignatureForNew, row.SignatureForReply, row.LastUsedAt, row.SentFolder, row.IsHidden, row.Verification)).ToArrayAsync(cancellationToken);

    public async Task PutAsync(AccountScope scope, IdentityDto identity, CancellationToken cancellationToken)
    {
        if (identity.IsDefault)
        {
            // At once, because the index allows one default at any moment.
            await Of(scope).Where(row => row.IsDefault && row.Id != identity.Id).ExecuteUpdateAsync(set => set.SetProperty(row => row.IsDefault, false), cancellationToken);
        }

        var row = await Of(scope).AsTracking().SingleOrDefaultAsync(row => row.Id == identity.Id, cancellationToken);
        if (row is null)
        {
            database.Identities.Add(row = new() { AccountId = scope.AccountId.Value, Id = identity.Id, Address = identity.Address, Origin = identity.Origin });
        }

        (row.DisplayName, row.ReplyTo, row.Origin, row.IsDefault) = (identity.DisplayName, identity.ReplyTo, identity.Origin, identity.IsDefault);
        (row.SignatureForNew, row.SignatureForReply, row.LastUsedAt) = (identity.SignatureForNew, identity.SignatureForReply, identity.LastUsedAt);
        (row.SentFolder, row.IsHidden, row.Verification) = (identity.SentFolder, identity.IsHidden, identity.Verification);
        await database.SaveChangesAsync(cancellationToken);
    }

    public Task DeleteAsync(AccountScope scope, Guid id, CancellationToken cancellationToken) =>
        Of(scope).Where(row => row.Id == id).ExecuteDeleteAsync(cancellationToken);

    public async Task<IReadOnlyList<SignatureDto>> ListSignaturesAsync(PrincipalScope scope, CancellationToken cancellationToken) =>
        await database.Signatures.Where(row => row.Account!.PrincipalId == scope.PrincipalId.Value).OrderBy(row => row.Name)
            .Select(row => new SignatureDto(row.Id, new AccountId(row.AccountId), row.Name, row.Html, row.IsTemplate)).ToArrayAsync(cancellationToken);

    public async Task PutSignatureAsync(AccountScope scope, SignatureDto signature, CancellationToken cancellationToken)
    {
        var row = await SignaturesOf(scope).AsTracking().SingleOrDefaultAsync(row => row.Id == signature.Id, cancellationToken);
        if (row is null)
        {
            database.Signatures.Add(new() { AccountId = scope.AccountId.Value, Id = signature.Id, Name = signature.Name, Html = signature.Html, IsTemplate = signature.IsTemplate });
        }
        else
        {
            (row.Name, row.Html, row.IsTemplate) = (signature.Name, signature.Html, signature.IsTemplate);
        }

        await database.SaveChangesAsync(cancellationToken);
    }

    public async Task DeleteSignatureAsync(AccountScope scope, Guid id, CancellationToken cancellationToken)
    {
        await SignaturesOf(scope).Where(row => row.Id == id).ExecuteDeleteAsync(cancellationToken);
        await Of(scope).Where(row => row.SignatureForNew == id).ExecuteUpdateAsync(set => set.SetProperty(row => row.SignatureForNew, (Guid?)null), cancellationToken);
        await Of(scope).Where(row => row.SignatureForReply == id).ExecuteUpdateAsync(set => set.SetProperty(row => row.SignatureForReply, (Guid?)null), cancellationToken);
    }

    private IQueryable<IdentityEntity> InScope(PrincipalScope scope) => database.Identities.Where(row => row.Account!.PrincipalId == scope.PrincipalId.Value);

    private IQueryable<IdentityEntity> Of(AccountScope scope) => InScope(new(scope.PrincipalId)).Where(row => row.AccountId == scope.AccountId.Value);

    private IQueryable<SignatureEntity> SignaturesOf(AccountScope scope) =>
        database.Signatures.Where(row => row.AccountId == scope.AccountId.Value && row.Account!.PrincipalId == scope.PrincipalId.Value);
}
