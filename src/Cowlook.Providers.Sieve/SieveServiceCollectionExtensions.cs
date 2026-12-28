using Cowlook.Core.Rules;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Cowlook.Providers.Sieve;

/// <summary>The only way into this assembly. Everything behind the interfaces of <c>Cowlook.Core.Rules</c> is internal.</summary>
public static class SieveServiceCollectionExtensions
{
    /// <summary>Registers <see cref="IFilterProviderFactory"/> for mail servers with ManageSieve. Logging has to be registered.</summary>
    public static IServiceCollection AddCowlookSieve(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        return services.AddSingleton<IFilterProviderFactory, SieveFilterProviderFactory>();
    }
}
