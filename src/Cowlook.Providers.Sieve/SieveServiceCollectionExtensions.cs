using Cowlook.Core.Configuration;
using Cowlook.Core.Mail;
using Cowlook.Core.Rules;
using Cowlook.Core.Sogo;
using Cowlook.Providers.Sieve.Script;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Cowlook.Providers.Sieve;

/// <summary>The only way into this assembly. Everything behind the interfaces of <c>Cowlook.Core.Rules</c> is internal.</summary>
public static class SieveServiceCollectionExtensions
{
    /// <summary>Registers <see cref="IFilterProviderFactory"/> for mail servers with ManageSieve, and a check for each of them. Logging has to be registered.</summary>
    public static IServiceCollection AddCowlookSieve(this IServiceCollection services, MailServers servers)
    {
        services.TryAddSingleton(TimeProvider.System);
        foreach (var server in servers.Linkable.Prepend(servers.Own))
        {
            if (server.Filters.Endpoint is { } endpoint)
            {
                services.AddSingleton<IMailServerProbe>(new SieveProbe(server, endpoint, server == servers.Own ? "" : $" {server.Id}"));
            }
        }

        services.AddSingleton<ISogoScriptReader, SogoScriptReader>();
        return services.AddSingleton<IFilterProviderFactory, SieveFilterProviderFactory>();
    }
}
