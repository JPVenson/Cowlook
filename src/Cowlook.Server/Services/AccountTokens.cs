using System.Collections.Concurrent;
using Cowlook.Core.Credentials;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;

namespace Cowlook.Server.Services;

/// <summary>
/// Access tokens of accounts whose provider takes no passwords. They live an hour, are made from the stored refresh token when somebody
/// needs one, and stay in memory. One account asks for one at a time, because providers use up refresh tokens (architecture/13, 5.2).
/// </summary>
internal sealed class AccountTokens(IOAuthClient provider, IServiceScopeFactory scopes, AccountPasswordProtector protector, TimeProvider clock)
{
    /// <summary>Whoever gets a token has this long to sign in with it.</summary>
    private static readonly TimeSpan Margin = TimeSpan.FromMinutes(5);

    /// <summary>
    /// So many fresh tokens in a row are refused before the person is asked. The first two follow each other at once, the third after a
    /// pause, so a short disturbance over there troubles nobody.
    /// </summary>
    private const int MostRefusals = 3;

    private readonly ConcurrentDictionary<AccountId, Holder> _holders = new();

    /// <returns>Null if there is no access any more.</returns>
    /// <exception cref="CredentialRefusedException">The person has not agreed to this use.</exception>
    /// <exception cref="BackEndUnavailableException">The provider did not answer.</exception>
    public async Task<BackEndCredential?> FindAsync(AccountDto account, CredentialUse use, CancellationToken cancellationToken)
    {
        var holder = _holders.GetOrAdd(account.Id, _ => new());
        await holder.Turn.WaitAsync(cancellationToken);
        try
        {
            if (await RunAsync(account.Scope, services => services.GetRequiredService<IAccountCredentialRepository>().FindAsync(account.Scope, CancellationToken.None)) is not { RefusedAt: null } stored)
            {
                return null;
            }

            if (holder.GrantId != stored.GrantId)
            {
                (holder.GrantId, holder.Refusals) = (stored.GrantId, 0);
                holder.Tokens.Clear();
            }

            if (!holder.Tokens.TryGetValue(use, out var token) || token.ExpiresAt - Margin <= clock.GetUtcNow())
            {
                // One that was good until its end has worked, so earlier refusals do not count any more.
                holder.Refusals = token is not null && use == CredentialUse.Mail ? 0 : holder.Refusals;
                if (await RenewAsync(account, stored, use) is not { } grant)
                {
                    return null;
                }

                holder.Tokens[use] = token = new(grant.AccessToken, $"{stored.GrantId}/{Guid.CreateVersion7():N}", grant.ExpiresAt, clock.GetUtcNow());
            }

            return new(account.Subject, token.Value, token.Id, account.BackEndId) { IsToken = true };
        }
        finally
        {
            holder.Turn.Release();
        }
    }

    /// <summary>The server has refused a token. The next caller gets another one.</summary>
    /// <returns>The grant that is over, because every fresh token was refused. Null if it is worth another try.</returns>
    public async Task<string?> DiscardAsync(AccountId accountId, BackEndCredential credential, CancellationToken cancellationToken)
    {
        if (!_holders.TryGetValue(accountId, out var holder))
        {
            return null;
        }

        await holder.Turn.WaitAsync(cancellationToken);
        try
        {
            if (holder.Tokens.FirstOrDefault(entry => entry.Value.Id == credential.GrantId) is not { Value: { } token } entry)
            {
                return null;
            }

            holder.Tokens.Remove(entry.Key);
            if (entry.Key != CredentialUse.Mail)
            {
                return null;
            }

            // One that worked for a while and then ended says nothing about the next.
            holder.Refusals = clock.GetUtcNow() - token.MadeAt < Margin ? holder.Refusals + 1 : 1;
            return holder.Refusals >= MostRefusals ? holder.GrantId : null;
        }
        finally
        {
            holder.Turn.Release();
        }
    }

    private async Task<OAuthGrant?> RenewAsync(AccountDto account, AccountCredentialDto stored, CredentialUse use)
    {
        if (protector.TryUnprotect(stored.ProtectedSecret) is not { } refreshToken)
        {
            return null;
        }

        OAuthGrant grant;
        try
        {
            // Not given up halfway: a refresh token that was used and not replaced here may be worth nothing any more.
            grant = await provider.RefreshAsync(account.BackEndId, refreshToken, use, CancellationToken.None);
        }
        catch (CredentialRefusedException) when (use == CredentialUse.Mail)
        {
            await RunAsync(account.Scope, async services =>
            {
                await services.GetRequiredService<IAccountLinkService>().NoteRefusedAsync(account.Scope, stored.GrantId, CancellationToken.None);
                return true;
            });
            return null;
        }

        return grant.RefreshToken is not { } next || next == refreshToken || await RunAsync(account.Scope, async services =>
        {
            await using var transaction = await services.GetRequiredService<IUnitOfWork>().BeginAsync(CancellationToken.None);
            var isReplaced = await services.GetRequiredService<IAccountCredentialRepository>().ReplaceSecretAsync(account.Scope, stored.GrantId, protector.Protect(next), CancellationToken.None);
            await transaction.CommitAsync(CancellationToken.None);
            return isReplaced;
        }) ? grant : null;
    }

    private async Task<T> RunAsync<T>(AccountScope account, Func<IServiceProvider, Task<T>> work)
    {
        await using var scope = scopes.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<DataScope>().Bind(new SystemScope(account));
        return await work(scope.ServiceProvider);
    }

    /// <param name="Id">Tells one token from the next in place of the grant.</param>
    private sealed record Token(string Value, string Id, DateTimeOffset ExpiresAt, DateTimeOffset MadeAt);

    private sealed class Holder
    {
        public SemaphoreSlim Turn { get; } = new(1);
        public Dictionary<CredentialUse, Token> Tokens { get; } = [];
        public string? GrantId { get; set; }
        public int Refusals { get; set; }
    }
}
