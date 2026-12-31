using System.Collections.Concurrent;
using System.Data.Common;
using Cowlook.Core.Configuration;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;

namespace Cowlook.Server.Services.Operations;

/// <summary>
/// Removes what has been kept long enough (D-50; architecture/06, section 9.1). Sessions, drafts and the outbox have clean-ups of
/// their own. Every step can be repeated, so an end in the middle costs nothing.
/// </summary>
internal sealed partial class RetentionJob(
    IServiceScopeFactory scopes, SystemScopeRunner runner, AccountCleaner cleaner, FileSweeper sweeper, ProtocolTrace traces, MailServers servers, RetentionOptions retention,
    TimeProvider clock, ILogger<RetentionJob> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromHours(1);

    // A server that starts has more important things to do.
    private static readonly TimeSpan FirstPause = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan RemovedBackEndGrace = TimeSpan.FromDays(7);
    private static readonly TimeSpan MissingFolderGrace = TimeSpan.FromDays(30);

    /// <summary>Somebody can leave a signature open for a while before saving it.</summary>
    private static readonly TimeSpan UnusedPictureGrace = TimeSpan.FromDays(2);

    private readonly ConcurrentQueue<(AccountScope Account, string Reason)> _requested = new();
    private readonly SemaphoreSlim _wake = new(0);

    /// <summary>When everything was gone through without a failure.</summary>
    public DateTimeOffset? LastSuccess { get; private set; }

    /// <summary>Asks for a purge from a place that must not wait for it. A request that a crash forgets is made up for by time.</summary>
    public void Request(AccountScope account, string reason)
    {
        _requested.Enqueue((account, reason));
        _wake.Release();
    }

    public override void Dispose()
    {
        _wake.Dispose();
        base.Dispose();
    }

    /// <summary>One complete round.</summary>
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        await PurgeRequestedAsync(cancellationToken);
        var now = clock.GetUtcNow();
        IReadOnlyList<AccountScope> unused;
        await using (var scope = scopes.CreateAsyncScope())
        {
            var store = scope.ServiceProvider.GetRequiredService<IRetentionRepository>();
            await store.DeleteMissingFoldersAsync(now - MissingFolderGrace, cancellationToken);
            await store.DeleteUnusedPicturesAsync(now - UnusedPictureGrace, cancellationToken);
            unused = await store.ListUnusedAsync(now - retention.AccountPurgeAfter, servers.Ids, now - RemovedBackEndGrace, cancellationToken);
        }

        foreach (var account in unused)
        {
            try
            {
                await ReleaseAsync(account, cancellationToken);
                await cleaner.PurgeAsync(account, AccountCleaner.Unused, cancellationToken);
            }
            catch (ResourceNotFoundException)
            {
                // Somebody removed the person since the list was made.
            }
        }

        await sweeper.SweepAsync(cancellationToken);
        traces.DeleteOld();
        LastSuccess = clock.GetUtcNow();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var next = clock.GetUtcNow() + FirstPause;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var pause = next - clock.GetUtcNow();
                if (pause > TimeSpan.Zero && await _wake.WaitAsync(pause, stoppingToken))
                {
                    await PurgeRequestedAsync(stoppingToken);
                    continue;
                }

                next = clock.GetUtcNow() + Interval;
                await RunAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception) when (exception is DbException or IOException or UnauthorizedAccessException or InvalidOperationException { InnerException: DbException })
            {
                LogFailure(exception.Message);
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                // A mistake in the clean-up is no reason to stop the server.
                LogUnexpected(exception);
            }
        }
    }

    private async Task PurgeRequestedAsync(CancellationToken cancellationToken)
    {
        while (_requested.TryDequeue(out var request))
        {
            try
            {
                await cleaner.PurgeAsync(request.Account, request.Reason, cancellationToken);
                if (request.Reason == AccountCleaner.MailboxGone)
                {
                    await PurgeAddedAsync(request.Account, cancellationToken);
                }
            }
            catch (ResourceNotFoundException)
            {
                // The account was removed meanwhile, and its cache with it.
            }
            catch
            {
                // The next round tries again.
                _requested.Enqueue(request);
                throw;
            }
        }
    }

    /// <summary>Gives the access back, because the visits in the background would fill the cache again. A message that still has to leave needs it.</summary>
    private Task ReleaseAsync(AccountScope account, CancellationToken cancellationToken) => runner.RunAsync<IServiceProvider>(new SystemScope(account), async services =>
    {
        var principal = new PrincipalScope(account.PrincipalId);
        if (!(await services.GetRequiredService<IOutboxRepository>().ListAsync(principal, DateTimeOffset.MaxValue, cancellationToken))
            .Any(send => send.AccountId == account.AccountId && send.State is SendStates.Scheduled or SendStates.Waiting or SendStates.Running))
        {
            await services.GetRequiredService<IAppPasswordRepository>().WithdrawAsync(principal, atOnce: true, cancellationToken);

            // Whoever comes back enters it again. A password nobody needs is only a danger.
            await services.GetRequiredService<IAccountCredentialRepository>().DeleteAsync(account, cancellationToken);
        }
    });

    /// <summary>The mailbox somebody signs in with is gone, so nobody can use what they have added to it.</summary>
    private async Task PurgeAddedAsync(AccountScope gone, CancellationToken cancellationToken)
    {
        IReadOnlyList<AccountDto> added;
        await using (var scope = scopes.CreateAsyncScope())
        {
            var principal = new PrincipalScope(gone.PrincipalId);
            scope.ServiceProvider.GetRequiredService<DataScope>().Bind(principal);
            added = [.. (await scope.ServiceProvider.GetRequiredService<IAccountRepository>().ListAsync(principal, cancellationToken)).Where(account => !account.IsPrimary)];
            foreach (var account in added)
            {
                await scope.ServiceProvider.GetRequiredService<IAccountCredentialRepository>().DeleteAsync(account.Scope, cancellationToken);
            }
        }

        foreach (var account in added)
        {
            await cleaner.PurgeAsync(account.Scope, AccountCleaner.MailboxGone, cancellationToken);
        }
    }

    [LoggerMessage(931, LogLevel.Error, "The clean-up failed unexpectedly.")]
    private partial void LogUnexpected(Exception exception);

    [LoggerMessage(930, LogLevel.Warning, "Old data could not be removed: {Reason}")]
    private partial void LogFailure(string reason);
}
