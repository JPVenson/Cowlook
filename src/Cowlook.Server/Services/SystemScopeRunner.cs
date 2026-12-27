using Cowlook.Core.Identifiers;

namespace Cowlook.Server.Services;

/// <summary>Runs work for one account outside a request. Every background job goes through here.</summary>
internal sealed class SystemScopeRunner(IServiceScopeFactory scopes)
{
    public async Task RunAsync<TService>(SystemScope scope, Func<TService, Task> work)
        where TService : notnull
    {
        await using var services = scopes.CreateAsyncScope();
        services.ServiceProvider.GetRequiredService<DataScope>().Bind(scope);
        await work(services.ServiceProvider.GetRequiredService<TService>());
    }
}
