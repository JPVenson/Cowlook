using Cowlook.Core.Credentials;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;

namespace Cowlook.Server.Services;

internal sealed class AppPasswordCredentialProvider(
    IAccountRepository accounts, IAppPasswordRepository passwords, AppPasswordProtector protector) : IBackEndCredentialProvider
{
    public async Task<BackEndCredential?> FindAsync(AccountScope scope, CancellationToken cancellationToken)
    {
        // One that is no longer wanted still works for messages on their way, until GrantSynchronizer gives it back (D-105).
        if (await passwords.FindAsync(scope, cancellationToken) is not { ProtectedSecret.Length: > 0 } password
            || protector.TryUnprotect(password.ProtectedSecret) is not { } secret)
        {
            return null;
        }

        var account = (await accounts.ListAsync(new(scope.PrincipalId), cancellationToken)).Single(account => account.Id == scope.AccountId);
        return new(account.Address, secret, password.GrantId);
    }
}
