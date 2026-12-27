using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;

namespace Cowlook.Server.Services.Development;

/// <summary>
/// A restart forgets the fictional messages but not the folders, so their stored counts are corrected before
/// the first request.
/// </summary>
internal sealed class DevelopmentMailboxStartup(IServiceScopeFactory scopes, SystemScopeRunner jobs) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<AccountScope> accounts;
        await using (var scope = scopes.CreateAsyncScope())
        {
            accounts = await scope.ServiceProvider.GetRequiredService<IAccountRepository>()
                .ListScopesByBackEndAsync(DevelopmentSignInService.BackEndId, cancellationToken);
        }

        foreach (var account in accounts)
        {
            await jobs.RunAsync<IDevelopmentMailboxService>(
                new(account), mailbox => mailbox.PrepareAsync(account, cancellationToken));
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
