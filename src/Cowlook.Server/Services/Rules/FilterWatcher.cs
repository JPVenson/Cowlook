using System.Collections.Concurrent;
using Cowlook.Core.Identifiers;
using Cowlook.Server.Services.Sync;

namespace Cowlook.Server.Services.Rules;

/// <summary>
/// Looks at the filters of people who are here, because ManageSieve does not tell about changes, and brings a filter up to
/// date soon after cowlook has renamed a folder.
/// </summary>
internal sealed partial class FilterWatcher(
    SystemScopeRunner runner, AccountFilters filters, IMailboxEngine engine, TimeProvider clock, ILogger<FilterWatcher> logger) : BackgroundService
{
    private static readonly TimeSpan Round = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan LookInterval = TimeSpan.FromMinutes(15);

    /// <summary>Whoever tidies up renames more than one folder.</summary>
    private static readonly TimeSpan Gathering = TimeSpan.FromSeconds(2);

    private readonly ConcurrentDictionary<AccountScope, bool> _requests = new();
    private readonly SemaphoreSlim _signal = new(0);

    /// <summary>A folder is somewhere else now or gone.</summary>
    public void NoteFoldersChanged(AccountScope scope)
    {
        if (_requests.TryAdd(scope, true))
        {
            _signal.Release();
        }
    }

    public override void Dispose()
    {
        _signal.Dispose();
        base.Dispose();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            if (await _signal.WaitAsync(Round, stoppingToken))
            {
                await Task.Delay(Gathering, stoppingToken);
            }

            await FollowFoldersAsync(stoppingToken);
            foreach (var scope in engine.ListPresentAccounts().Where(scope => filters.IsUnread(scope.AccountId, clock.GetUtcNow() - LookInterval)))
            {
                await RefreshAsync(scope, onlyIfUsed: false, stoppingToken);

                // Looking at everybody takes a while. Until a rule knows the new name of its folder it files nothing there, so that comes first.
                await FollowFoldersAsync(stoppingToken);
            }

            filters.Sweep();
        }
    }

    private async Task FollowFoldersAsync(CancellationToken cancellationToken)
    {
        foreach (var scope in _requests.Keys)
        {
            _requests.TryRemove(scope, out _);
            await RefreshAsync(scope, onlyIfUsed: true, cancellationToken);
        }
    }

    private async Task RefreshAsync(AccountScope scope, bool onlyIfUsed, CancellationToken cancellationToken)
    {
        try
        {
            await runner.RunAsync<IMailboxFilterService>(new SystemScope(scope), service => service.RefreshAsync(scope, onlyIfUsed, cancellationToken));
        }
        catch (Exception exception) when (exception is not (OutOfMemoryException or OperationCanceledException))
        {
            // One mailbox must not keep the others from being looked at. The next round tries again.
            LogFailure(scope.AccountId.Value, exception.Message);
        }
    }

    [LoggerMessage(823, LogLevel.Warning, "The filter of account {AccountId} could not be looked at: {Reason}", EventName = "FilterNotRead")]
    private partial void LogFailure(Guid accountId, string reason);
}
