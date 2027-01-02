using System.Collections.Concurrent;
using System.Data.Common;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Cowlook.Server.Services.Mail;

namespace Cowlook.Server.Services.Dmarc;

/// <summary>Reads DMARC reports as they arrive, whether their reader is here or not.</summary>
internal sealed partial class DmarcWorker(IServiceScopeFactory scopes, TimeProvider clock, ILogger<DmarcWorker> logger) : BackgroundService
{
    /// <summary>A year and a bit, so that the same month a year ago can be compared.</summary>
    public static readonly TimeSpan Kept = TimeSpan.FromDays(400);

    private static readonly TimeSpan Round = TimeSpan.FromMinutes(10);

    /// <summary>For a mailbox that cannot be reached, for example because the person has signed out everywhere.</summary>
    private static readonly TimeSpan AfterFailure = TimeSpan.FromHours(1);

    private readonly ConcurrentDictionary<AccountId, DateTimeOffset> _pauses = new();
    private readonly SemaphoreSlim _wake = new(0);
    private DateTimeOffset _purgedAt;

    /// <summary>Somebody has just set it up and looks at an empty page.</summary>
    public void Wake() => _wake.Release();

    public override void Dispose()
    {
        _wake.Dispose();
        base.Dispose();
    }

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<DmarcMailboxDto> mailboxes;
        var now = clock.GetUtcNow();
        await using (var services = scopes.CreateAsyncScope())
        {
            var reports = services.ServiceProvider.GetRequiredService<IDmarcRepository>();
            if (now - _purgedAt > TimeSpan.FromDays(1))
            {
                _purgedAt = now;
                await reports.PurgeAsync(now - Kept, cancellationToken);
            }

            mailboxes = await reports.ListMailboxesAsync(cancellationToken);
        }

        foreach (var mailbox in mailboxes)
        {
            var account = mailbox.Account;
            if (mailbox.LastRunAt is not null && _pauses.TryGetValue(account.AccountId, out var until) && until > now)
            {
                continue;
            }

            try
            {
                await using var services = scopes.CreateAsyncScope();
                services.ServiceProvider.GetRequiredService<DataScope>().Bind(new SystemScope(account));
                var added = await services.ServiceProvider.GetRequiredService<IDmarcService>().RunAsync(mailbox, cancellationToken);
                _pauses.TryRemove(account.AccountId, out _);
                if (added != 0)
                {
                    LogAdded(account.AccountId.Value, added);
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
            catch (Exception exception) when (exception is DbException or InvalidOperationException { InnerException: DbException } or DuplicateKeyException)
            {
                LogPostponed(exception.Message);
            }
        }
    }

    [LoggerMessage(787, LogLevel.Information, "{Reports} DMARC reports of account {AccountId} were read.")]
    private partial void LogAdded(Guid accountId, int reports);

    [LoggerMessage(788, LogLevel.Information, "DMARC reports could not be read yet: {Reason}")]
    private partial void LogPostponed(string reason);
}
