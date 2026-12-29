using System.Collections.Concurrent;
using Cowlook.Contracts;
using Cowlook.Core.Configuration;
using Cowlook.Core.Credentials;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Cowlook.Core.Rules;

namespace Cowlook.Server.Services.Rules;

/// <summary>The filters of the accounts that were looked at recently.</summary>
internal sealed class AccountFilters(IServiceScopeFactory scopes, IFilterProviderFactory providers, MailServers servers, TimeProvider clock)
{
    private static readonly TimeSpan IdleTime = TimeSpan.FromHours(1);

    private readonly ConcurrentDictionary<AccountId, AccountFilter> _filters = new();

    /// <summary>Accounts of servers without filters. There is nothing to look at.</summary>
    private readonly ConcurrentDictionary<AccountId, bool> _without = new();

    /// <summary>The filters of a server, or null if there are none.</summary>
    public FilterOptions? FindOptions(string backEndId) => servers.Find(backEndId) is { Filters: { Endpoint: not null } options } ? options : null;

    /// <exception cref="RequestRefusedException">The server of the account has no filters.</exception>
    public AccountFilter Get(AccountDto account)
    {
        if (servers.Find(account.BackEndId) is not { Filters.Endpoint: { } endpoint } server)
        {
            throw new RequestRefusedException(ProblemCodes.UnsupportedByAccount, "The mail server of this account has no rules.");
        }

        var filter = _filters.GetOrAdd(account.Id, _ => new(providers.Create(new FilterAccount(
            account.Id, endpoint, token => FindCredentialAsync(account.Scope, token))
        {
            TrustAnchorFile = server.TrustAnchorFile,
            Security = endpoint.Security == TransportSecurity.None ? FilterTransportSecurity.NoneForDevelopment : FilterTransportSecurity.StartTls
        })));
        filter.UsedAt = clock.GetUtcNow();
        return filter;
    }

    /// <summary>Whether nobody has asked the mail server since then.</summary>
    public bool IsUnread(AccountId account, DateTimeOffset since) => !_without.ContainsKey(account) && (!_filters.TryGetValue(account, out var filter) || filter.AskedAt < since);

    /// <summary>The server of the account has no filters, and it gets none before the next start.</summary>
    public void NoteWithout(AccountId account) => _without[account] = true;

    /// <summary>Forgets what nobody has used for a while.</summary>
    public void Sweep()
    {
        var limit = clock.GetUtcNow() - IdleTime;
        foreach (var (account, filter) in _filters)
        {
            if (filter.UsedAt < limit && filter.Turn.CurrentCount == 1)
            {
                _filters.TryRemove(new(account, filter));
            }
        }
    }

    /// <summary>In a scope of its own, because the provider outlives the request that needed it first.</summary>
    private async ValueTask<FilterCredential> FindCredentialAsync(AccountScope scope, CancellationToken cancellationToken)
    {
        await using var services = scopes.CreateAsyncScope();
        services.ServiceProvider.GetRequiredService<DataScope>().Bind(new SystemScope(scope));
        return await services.ServiceProvider.GetRequiredService<IBackEndCredentialProvider>().FindAsync(scope, cancellationToken) is { } credential
            ? new(credential.UserName, credential.Password)
            : throw new CredentialRefusedException("There is no app password for this account any more.");
    }
}
