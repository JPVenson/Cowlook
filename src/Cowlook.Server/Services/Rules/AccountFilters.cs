using System.Collections.Concurrent;
using Cowlook.Core.Configuration;
using Cowlook.Core.Credentials;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Rules;

namespace Cowlook.Server.Services.Rules;

/// <summary>The filters of the accounts that were looked at recently.</summary>
internal sealed class AccountFilters(IServiceScopeFactory scopes, IFilterProviderFactory providers, BackEndOptions backEnd, TimeProvider clock)
{
    private static readonly TimeSpan IdleTime = TimeSpan.FromHours(1);

    private readonly ConcurrentDictionary<AccountId, AccountFilter> _filters = new();

    public AccountFilter Get(AccountScope scope)
    {
        var filter = _filters.GetOrAdd(scope.AccountId, _ => new(providers.Create(new FilterAccount(
            scope.AccountId, backEnd.Filters.Endpoint, token => FindCredentialAsync(scope, token))
        {
            TrustAnchorFile = backEnd.TrustAnchorFile,
            Security = backEnd.IsMailcow ? FilterTransportSecurity.StartTls : FilterTransportSecurity.NoneForDevelopment
        })));
        filter.UsedAt = clock.GetUtcNow();
        return filter;
    }

    /// <summary>Whether nobody has asked the mail server since then.</summary>
    public bool IsUnread(AccountId account, DateTimeOffset since) => !_filters.TryGetValue(account, out var filter) || filter.AskedAt < since;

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
