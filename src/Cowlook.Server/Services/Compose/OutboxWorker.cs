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
internal sealed partial class OutboxWorker(IServiceScopeFactory scopes, TimeProvider clock, ILogger<OutboxWorker> logger) : BackgroundService
{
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

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await RunAsync((services, now) => services.GetRequiredService<IOutboxRepository>().RecoverAsync(now, stoppingToken));
        var nextCleanUp = DateTimeOffset.MinValue;
        while (!stoppingToken.IsCancellationRequested)
        {
            var pause = Round;
            await RunAsync(async (services, now) =>
            {
                var outbox = services.GetRequiredService<IOutboxRepository>();
                foreach (var group in (await outbox.ListDueAsync(now, stoppingToken)).GroupBy(item => item.Account))
                {
                    Start(group.Key, [.. group.Select(item => item.Id)], stoppingToken);
                }

                if (await outbox.FindNextDueAsync(stoppingToken) is { } next && next > now && next - now < pause)
                {
                    pause = next - now;
                }

                await CopyDraftsAsync(services.GetRequiredService<IDraftRepository>(), services.GetRequiredService<DraftCopier>(), now, stoppingToken);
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

    private void Start(AccountScope account, Guid[] operations, CancellationToken stoppingToken)
    {
        if (_busy.ContainsKey(account.AccountId))
        {
            return;
        }

        _busy[account.AccountId] = Task.Run(async () =>
        {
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
            }
        }, CancellationToken.None);
    }

    private async Task CopyDraftsAsync(IDraftRepository drafts, DraftCopier copier, DateTimeOffset now, CancellationToken cancellationToken)
    {
        foreach (var (account, id) in await drafts.ListWithoutCopyAsync(now - QuietPeriod, cancellationToken))
        {
            try
            {
                await copier.StoreAsync(account, id, cancellationToken);
            }
            catch (Exception exception) when (exception is BackEndUnavailableException or BackEndRefusedException or CredentialRefusedException or RequestRefusedException
                or FolderChangedException or ResourceNotFoundException)
            {
                // The draft is safe in the store. The next round tries again.
                LogCopy(exception.Message);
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
            await scope.ServiceProvider.GetRequiredService<IDraftRepository>().DeleteAsync(account, id, cancellationToken);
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
