using System.Collections.Concurrent;
using Cowlook.Core.Configuration;
using Cowlook.Core.Diagnostics;
using Cowlook.Core.Rules;
using Cowlook.Providers.Sieve.Protocol;
using Microsoft.Extensions.Logging;

namespace Cowlook.Providers.Sieve;

internal sealed class SieveFilterProviderFactory(TimeProvider clock, ILogger<SieveFilterProvider> logger, IProtocolTrace? trace = null) : IFilterProviderFactory
{
    // mailcow lets 100 logins run at the same time, for everybody together.
    private const int MaxConnectionsPerServer = 4;

    private readonly ConcurrentDictionary<EndpointOptions, SemaphoreSlim> _slots = new();

    public FilterProviders Create(FilterAccount account)
    {
        ArgumentNullException.ThrowIfNull(account);
        var slots = _slots.GetOrAdd(account.Endpoint, _ => new SemaphoreSlim(MaxConnectionsPerServer, MaxConnectionsPerServer));
        var provider = new SieveFilterProvider(account, OpenAsync, ManageSieveLimits.Default, slots, clock, logger);
        return new FilterProviders(provider, provider);
    }

    private async Task<IManageSieveClient> OpenAsync(FilterAccount account, CancellationToken cancellationToken)
    {
        var client = await ManageSieveClient.ConnectAsync(account, ManageSieveLimits.Default, clock, cancellationToken);
        try
        {
            var credential = await account.GetCredentialAsync(cancellationToken);
            client.Trace = trace?.Open(credential.LoginName, "sieve");
            await client.AuthenticateAsync(credential, cancellationToken);
            return client;
        }
        catch
        {
            await client.DisposeAsync();
            throw;
        }
    }
}
