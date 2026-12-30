using System.Collections.Concurrent;
using System.Data.Common;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;

namespace Cowlook.Server.Services.Mail;

/// <summary>Clears away once a day what people have ordered, whether they are here or not.</summary>
internal sealed partial class CleanUpWorker(IServiceScopeFactory scopes, TimeProvider clock, ILogger<CleanUpWorker> logger) : BackgroundService
{
    private static readonly TimeSpan Round = TimeSpan.FromMinutes(10);

    /// <summary>Less than a day, so that it stays at about the same time.</summary>
    private static readonly TimeSpan Interval = TimeSpan.FromHours(23);

    /// <summary>For a mailbox that cannot be reached, for example because the person has signed out everywhere.</summary>
    private static readonly TimeSpan AfterFailure = TimeSpan.FromHours(1);

    private readonly ConcurrentDictionary<AccountId, DateTimeOffset> _pauses = new();
    private readonly SemaphoreSlim _wake = new(0);

    /// <summary>Something new does not have to wait for its first time.</summary>
    public void Wake() => _wake.Release();

    public override void Dispose()
    {
        _wake.Dispose();
        base.Dispose();
    }

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<CleanUpDto> due;
        var now = clock.GetUtcNow();
        await using (var services = scopes.CreateAsyncScope())
        {
            due = await services.ServiceProvider.GetRequiredService<ICleanUpRepository>().ListDueAsync(now - Interval, cancellationToken);
        }

        foreach (var cleanUp in due)
        {
            var account = cleanUp.Account;
            if (_pauses.TryGetValue(account.AccountId, out var until) && until > now)
            {
                continue;
            }

            try
            {
                await using var services = scopes.CreateAsyncScope();
                services.ServiceProvider.GetRequiredService<DataScope>().Bind(new SystemScope(account));
                var removed = await services.ServiceProvider.GetRequiredService<ICleanUpService>().RunAsync(cleanUp, cancellationToken);
                _pauses.TryRemove(account.AccountId, out _);
                if (removed != 0)
                {
                    LogRemoved(account.AccountId.Value, removed);
                }
            }
            catch (Exception exception) when (exception is BackEndUnavailableException or BackEndRefusedException or CredentialRefusedException or FolderChangedException or ResourceNotFoundException
                or RequestRefusedException or IOException)
            {
                _pauses[account.AccountId] = now + AfterFailure;
                LogPostponed(exception.Message);
            }
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await _wake.WaitAsync(Round, stoppingToken);
                await RunAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception) when (exception is DbException or InvalidOperationException { InnerException: DbException })
            {
                LogPostponed(exception.Message);
            }
        }
    }

    [LoggerMessage(785, LogLevel.Information, "{Messages} messages of account {AccountId} were cleared away as ordered.")]
    private partial void LogRemoved(Guid accountId, int messages);

    [LoggerMessage(786, LogLevel.Information, "A folder could not be cleaned up yet: {Reason}")]
    private partial void LogPostponed(string reason);
}
