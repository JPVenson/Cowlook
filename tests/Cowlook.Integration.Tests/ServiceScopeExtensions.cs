using Cowlook.Core.Identifiers;
using Microsoft.Extensions.DependencyInjection;

namespace Cowlook.Integration.Tests;

internal static class ServiceScopeExtensions
{
    /// <summary>Runs work the way a request does: in a scope of its own that sees one principal, or nobody.</summary>
    public static async Task<TResult> InScopeAsync<TResult>(
        this IServiceProvider services, PrincipalScope? principal, Func<IServiceProvider, Task<TResult>> work)
    {
        await using var scope = services.CreateAsyncScope();
        if (principal is { } bound)
        {
            scope.ServiceProvider.GetRequiredService<DataScope>().Bind(bound);
        }

        return await work(scope.ServiceProvider);
    }

    public static Task InScopeAsync(this IServiceProvider services, PrincipalScope? principal, Func<IServiceProvider, Task> work) =>
        services.InScopeAsync(principal, async provider =>
        {
            await work(provider);
            return true;
        });
}
