using Cowlook.Core.Configuration;
using Cowlook.Core.Credentials;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;

namespace Cowlook.Server.Services;

/// <summary>The app password of the own mail server, or for an account somebody has added the password they have entered or a token of its provider.</summary>
internal sealed class AccountCredentialProvider(
    IAccountRepository accounts, IAppPasswordRepository appPasswords, IAccountCredentialRepository entered, AppPasswordProtector appPasswordProtector, AccountPasswordProtector passwordProtector,
    AccountTokens tokens, MailServers servers) : IBackEndCredentialProvider
{
    public async Task<BackEndCredential?> FindAsync(AccountScope scope, CancellationToken cancellationToken, CredentialUse use)
    {
        if ((await accounts.ListAsync(new(scope.PrincipalId), cancellationToken)).FirstOrDefault(account => account.Id == scope.AccountId) is not { } account)
        {
            return null;
        }

        return account.BackEndId == servers.Own.Id ? await FindAppPasswordAsync(account, cancellationToken)
            : servers.Find(account.BackEndId)?.OAuth is not null ? await tokens.FindAsync(account, use, cancellationToken)
            : await FindEnteredAsync(account, cancellationToken);
    }

    private async Task<BackEndCredential?> FindAppPasswordAsync(AccountDto account, CancellationToken cancellationToken)
    {
        // One that is no longer wanted still works for messages on their way, until GrantSynchronizer gives it back (D-105).
        return await appPasswords.FindAsync(account.Scope, cancellationToken) is { ProtectedSecret.Length: > 0 } password
            && appPasswordProtector.TryUnprotect(password.ProtectedSecret) is { } secret ? new(account.Address, secret, password.GrantId, account.BackEndId) : null;
    }

    private async Task<BackEndCredential?> FindEnteredAsync(AccountDto account, CancellationToken cancellationToken)
    {
        // A refused one is never shown again: most servers shut out whoever goes on trying, and that would be everybody here.
        return await entered.FindAsync(account.Scope, cancellationToken) is { RefusedAt: null } password
            && passwordProtector.TryUnprotect(password.ProtectedSecret) is { } secret ? new(account.Subject, secret, password.GrantId, account.BackEndId) : null;
    }
}
