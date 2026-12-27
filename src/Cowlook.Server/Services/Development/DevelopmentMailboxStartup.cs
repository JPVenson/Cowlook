using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;

namespace Cowlook.Server.Services.Development;

/// <summary>
/// A restart forgets the fictional messages but not the folders, so their stored counts are corrected before
/// the first request.
/// </summary>
internal sealed class DevelopmentMailboxStartup(IServiceScopeFactory scopes) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await using var listing = scopes.CreateAsyncScope();
        var accounts = await listing.ServiceProvider.GetRequiredService<IAccountRepository>()
            .ListScopesByBackEndAsync(DevelopmentSignInService.BackEndId, cancellationToken);
        foreach (var principal in accounts.Select(account => new PrincipalScope(account.PrincipalId)).Distinct())
        {
            // One unit of work per principal, because it can only ever see the rows of one.
            await using var work = scopes.CreateAsyncScope();
            work.ServiceProvider.GetRequiredService<DataScope>().Bind(principal);
            await work.ServiceProvider.GetRequiredService<IDevelopmentMailboxService>().PrepareAsync(principal, cancellationToken);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
