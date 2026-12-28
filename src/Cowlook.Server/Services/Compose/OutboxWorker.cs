using System.Collections.Concurrent;
using System.Data.Common;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;

namespace Cowlook.Server.Services.Compose;

/// <summary>
/// Sends what is due, one message at a time for each account, and keeps the copies of drafts up to date. It works from the
/// store alone, so a restart loses nothing.
/// </summary>
internal sealed partial class OutboxWorker(IServiceScopeFactory scopes, DraftCopier copier, TimeProvider clock, ILogger<OutboxWorker> logger) : BackgroundService
{
    private const int MaxCopies = 4;
    private static readonly TimeSpan Round = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan KeepEnded = TimeSpan.FromDays(7);

    /// <summary>How long somebody has to stop writing before the copy in the mailbox follows.</summary>
    private static readonly TimeSpan QuietPeriod = TimeSpan.FromSeconds(30);

    private static readonly TimeSpan KeepUntouched = TimeSpan.FromDays(1);

    private readonly SemaphoreSlim _wake = new(0);
    private readonly ConcurrentDictionary<AccountId, Task> _busy = new();

    public void Wake() => _wake.Release();

    public override void Dispose()
    {
        _wake.Dispose();
        base.Dispose();
    }

    /// <summary>Two loops, because a mailbox that answers slowly must not hold up the mail of everybody else.</summary>
    protected override Task ExecuteAsync(CancellationToken stoppingToken) => Task.WhenAll(SendAsync(stoppingToken), CopyAsync(stoppingToken));

    private async Task SendAsync(CancellationToken stoppingToken)
    {
        var nextCleanUp = DateTimeOffset.MinValue;
        while (!stoppingToken.IsCancellationRequested)
        {
            var pause = Round;
            await RunAsync(async (services, now) =>
            {
                var outbox = services.GetRequiredService<IOutboxRepository>();
                await outbox.RecoverAsync([.. _busy.Keys], now, stoppingToken);
                foreach (var group in (await outbox.ListDueAsync(now, stoppingToken)).GroupBy(item => item.Account))
                {
                    Start(group.Key, [.. group.Select(item => item.Id)], stoppingToken);
                }

                foreach (var (account, id) in await outbox.ListArrivedAsync(now - KeepEnded, stoppingToken))
                {
                    await SettleAsync(account, id, stoppingToken);
                }

                if (await outbox.FindNextDueAsync(stoppingToken) is { } next && next > now && next - now < pause)
                {
                    pause = next - now;
                }

                if (now >= nextCleanUp)
                {
                    nextCleanUp = now.AddHours(1);
                    await CleanUpAsync(services, now, stoppingToken);
                }
            });
            try
            {
                await _wake.WaitAsync(pause, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }

        await Task.WhenAll(_busy.Values).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
    }

    /// <summary>The sender was a recipient as well, so the message itself says that it was sent.</summary>
    private async Task SettleAsync(AccountScope account, Guid id, CancellationToken cancellationToken)
    {
        await using var services = scopes.CreateAsyncScope();
        services.ServiceProvider.GetRequiredService<DataScope>().Bind(new SystemScope(account));
        try
        {
            await services.ServiceProvider.GetRequiredService<IOutboxService>().ResolveAsync(new(account.PrincipalId), id, "arrived", cancellationToken);
        }
        catch (RequestRefusedException)
        {
            // Somebody has decided a moment ago.
        }
    }

    private async Task CopyAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Round, clock);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                IReadOnlyList<(AccountScope Account, Guid Id)> drafts = [];
                await RunAsync(async (services, now) => drafts = await services.GetRequiredService<IDraftRepository>().ListWithoutCopyAsync(now - QuietPeriod, stoppingToken));
                await Parallel.ForEachAsync(drafts.GroupBy(draft => draft.Account), new ParallelOptions { MaxDegreeOfParallelism = MaxCopies, CancellationToken = stoppingToken },
                    async (group, token) => await CopyDraftsAsync(group.Key, [.. group.Select(draft => draft.Id)], token));
            }
        }
        catch (OperationCanceledException)
        {
            // The server stops. The drafts are safe in the store.
        }
    }

    private void Start(AccountScope account, Guid[] operations, CancellationToken stoppingToken)
    {
        if (_busy.ContainsKey(account.AccountId))
        {
            return;
        }

        // The entry is there before the work begins, or the work could end before it and leave the account busy for ever.
        var begin = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _busy[account.AccountId] = Task.Run(async () =>
        {
            await begin.Task;
            try
            {
                foreach (var operation in operations.TakeWhile(_ => !stoppingToken.IsCancellationRequested))
                {
                    await using var services = scopes.CreateAsyncScope();
                    services.ServiceProvider.GetRequiredService<DataScope>().Bind(new SystemScope(account));
                    await services.ServiceProvider.GetRequiredService<SendJob>().RunAsync(account, operation);
                }
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                LogFailure(exception, account.AccountId.Value);
            }
            finally
            {
                _busy.TryRemove(account.AccountId, out _);

                // Whatever came meanwhile was passed over, because this account was busy.
                Wake();
            }
        }, CancellationToken.None);
        begin.SetResult();
    }

    private async Task CopyDraftsAsync(AccountScope account, IReadOnlyList<Guid> drafts, CancellationToken cancellationToken)
    {
        foreach (var draft in drafts)
        {
            try
            {
                await copier.StoreAsync(account, draft, cancellationToken);
            }
            catch (Exception exception) when (exception is not OutOfMemoryException && !cancellationToken.IsCancellationRequested)
            {
                // The draft is safe in the store, and the next round tries again. One that never works must not keep the others from theirs.
                LogCopy(exception.Message);
                if (exception is BackEndUnavailableException or CredentialRefusedException)
                {
                    return;
                }
            }
        }
    }

    private async Task CleanUpAsync(IServiceProvider services, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await services.GetRequiredService<IOutboxRepository>().DeleteEndedAsync(now - KeepEnded, cancellationToken);
        foreach (var (account, id) in await services.GetRequiredService<IDraftRepository>().ListUntouchedAsync(now - KeepUntouched, cancellationToken))
        {
            await using var scope = scopes.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<DataScope>().Bind(new SystemScope(account));
            var drafts = scope.ServiceProvider.GetRequiredService<IDraftRepository>();
            if (await drafts.FindAsync(new(account.PrincipalId), id, cancellationToken) is { LockedBy: null, Revision: 1 } draft)
            {
                await drafts.DeleteAsync(account, id, cancellationToken);
                copier.DeleteFiles(draft);
            }
        }
    }

    private async Task RunAsync(Func<IServiceProvider, DateTimeOffset, Task> work)
    {
        try
        {
            await using var services = scopes.CreateAsyncScope();
            await work(services.ServiceProvider, clock.GetUtcNow());
        }
        catch (Exception exception) when (exception is DbException or OperationCanceledException or InvalidOperationException { InnerException: DbException })
        {
            LogStore(exception.Message);
        }
    }

    [LoggerMessage(760, LogLevel.Error, "Sending for account {AccountId} failed unexpectedly.")]
    private partial void LogFailure(Exception exception, Guid accountId);

    [LoggerMessage(761, LogLevel.Warning, "The outbox could not be read: {Reason}")]
    private partial void LogStore(string reason);

    [LoggerMessage(762, LogLevel.Information, "A draft could not be copied into the mailbox: {Reason}")]
    private partial void LogCopy(string reason);
}
