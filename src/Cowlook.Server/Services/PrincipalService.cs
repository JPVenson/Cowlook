using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;

namespace Cowlook.Server.Services;

internal sealed class PrincipalService(
    IPrincipalRepository principals,
    IAccountRepository accounts,
    ISettingsRepository settings,
    IChangeScopeRepository changes,
    IUnitOfWork unitOfWork,
    DataScope dataScope,
    IServiceScopeFactory scopes,
    TimeProvider clock) : IPrincipalService
{
    public async Task<PrincipalScope> FindOrCreateAsync(SignInIdentity identity, CancellationToken cancellationToken)
    {
        if (await FindAsync(identity, cancellationToken) is { } existing)
        {
            return existing;
        }

        try
        {
            return await CreateAsync(identity, cancellationToken);
        }
        catch (DuplicateKeyException)
        {
            // Another browser completed the same first sign-in a moment earlier.
            return await FindAsync(identity, cancellationToken) ?? throw new ResourceNotFoundException("principal");
        }
    }

    private async Task<PrincipalScope?> FindAsync(SignInIdentity identity, CancellationToken cancellationToken)
    {
        if (await principals.FindByIdentityAsync(identity.BackEndId, identity.Subject, cancellationToken) is not { } principal)
        {
            return null;
        }

        var scope = new PrincipalScope(principal.Id);
        if (identity.MailboxCreatedAt is { } createdAt && principal.MailboxCreatedAt != createdAt)
        {
            // Another mailbox under an address that was used before. Its owner must not see what the other one left (D-67).
            // In a scope of its own, because this one is going to work for the new principal.
            await using var services = scopes.CreateAsyncScope();
            services.ServiceProvider.GetRequiredService<DataScope>().Bind(scope);
            await services.ServiceProvider.GetRequiredService<IPrincipalRepository>().DeleteAsync(scope, cancellationToken);
            return null;
        }

        dataScope.Bind(scope);
        await principals.RecordSignInAsync(scope, clock.GetUtcNow(), cancellationToken);
        return scope;
    }

    private async Task<PrincipalScope> CreateAsync(SignInIdentity identity, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var scope = new PrincipalScope(PrincipalId.New());
        var account = new AccountDto(AccountId.New(), scope.PrincipalId, identity.BackEndId, identity.BackEndType,
            identity.Subject, identity.Address, identity.AccountDisplayName, IsPrimary: true, CreatedAt: now);

        await using var transaction = await unitOfWork.BeginAsync(cancellationToken);
        principals.Add(new(scope.PrincipalId, identity.BackEndId, identity.Subject, identity.DisplayName, CreatedAt: now,
            identity.MailboxCreatedAt));
        changes.Add(scope);
        settings.Add(scope, now);
        accounts.Add(account);
        changes.Add(account.Scope);
        await transaction.CommitAsync(cancellationToken);

        dataScope.Bind(scope);
        return scope;
    }
}
