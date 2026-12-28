using System.Data.Common;
using Cowlook.Core.Credentials;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Mail;
using Cowlook.Server.Services.Operations;

namespace Cowlook.Server.Services.Sync;

/// <summary>
/// Everything one account does at its mail server. Work runs one piece at a time on one connection, and each piece stores its
/// result before the next one starts, so nothing can come between a change at the server and its trace in the store. A second
/// connection only waits for news.
/// </summary>
internal sealed partial class AccountActor : IAsyncDisposable
{
    private static readonly TimeSpan WatchInterval = TimeSpan.FromMinutes(1);

    /// <summary>
    /// Dovecot looks only once an hour on the same connection whether somebody else has begun to share folders. So the folders are listed
    /// on one that is younger than this.
    /// </summary>
    private static readonly TimeSpan FreshFor = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan ShortestPause = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan LongestPause = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan AfterRefusal = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan AfterTrouble = TimeSpan.FromMilliseconds(250);

    private readonly IServiceScopeFactory _scopes;
    private readonly IMailStoreFactory _stores;
    private readonly RefusedCredentials _refusals;
    private readonly StorageGuard _storage;
    private readonly TimeProvider _clock;
    private readonly ILogger<AccountActor> _logger;
    private readonly PriorityQueue<Job, (JobPriority, long)> _jobs = new();
    private readonly Lock _gate = new();
    private readonly SemaphoreSlim _signal = new(0);
    private readonly CancellationTokenSource _stop = new();
    private readonly FolderReader _reader;
    private readonly Task _work;
    private readonly Task _watch;

    private IMailStore? _store;
    private DateTimeOffset _openedAt;
    private long _number;
    private bool _isSyncQueued, _isRenewalWanted, _isClosed;
    private int _failures;
    private DateTimeOffset _nextAttempt;
    private DateTimeOffset _nextRepeat;
    private Exception? _lastFailure;

    public AccountActor(
        AccountScope scope, IServiceScopeFactory scopes, IMailStoreFactory stores, RefusedCredentials refusals, StorageGuard storage, TimeProvider clock, ILogger<AccountActor> logger)
    {
        (Scope, _scopes, _stores, _refusals, _storage, _clock, _logger) = (scope, scopes, stores, refusals, storage, clock, logger);
        _reader = new(scope);
        _work = Task.Run(WorkAsync);
        _watch = Task.Run(WatchAsync);
    }

    public AccountScope Scope { get; }

    /// <summary>Until then the account stays, whether somebody is here or not.</summary>
    public DateTimeOffset KeepUntil { get; set; }

    public AccountActivity Activity { get; private set; } = new("starting");

    public Task<T> RunAsync<T>(JobPriority priority, Func<IMailStore, IServiceProvider, Task<T>> work, CancellationToken abandon)
    {
        var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);

        // Whoever does not wait any longer gets an answer at once. A job that has begun still ends, because its result counts.
        var registration = abandon.Register(() => completion.TrySetCanceled(abandon));
        _ = completion.Task.ContinueWith(_ => registration.Dispose(), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
        Enqueue(priority, new(async (store, services) => completion.TrySetResult(await work(store, services)), exception => completion.TrySetException(exception),
            () => completion.Task.IsCompleted));
        return completion.Task;
    }

    /// <param name="wantsFresh">Somebody is looking for something new, for example a folder a colleague has just shared.</param>
    public void RequestSync(bool wantsFresh = false)
    {
        lock (_gate)
        {
            _isRenewalWanted |= wantsFresh;
            if (_isSyncQueued)
            {
                return;
            }

            _isSyncQueued = true;
        }

        Enqueue(JobPriority.Live, new(async (store, services) =>
        {
            lock (_gate)
            {
                _isSyncQueued = false;
            }

            foreach (var folder in await _reader.ListAsync(store, services, _stop.Token))
            {
                Enqueue(JobPriority.Live, new((connection, scope) => _reader.ReadAsync(connection, scope, folder, _stop.Token), Ignore));
            }

            Activity = new(_reader.HasGaps ? "backfilling" : "live");
        }, _ =>
        {
            lock (_gate)
            {
                _isSyncQueued = false;
            }
        }, NeedsFreshConnection: true));
    }

    public void RequestOlder(FolderId folderId) =>
        Enqueue(JobPriority.Fill, new((store, services) => _reader.ReadOlderAsync(store, services, folderId, _stop.Token), Ignore));

    public async ValueTask DisposeAsync()
    {
        lock (_gate)
        {
            _isClosed = true;
        }

        await _stop.CancelAsync();
        _signal.Release();
        await Task.WhenAll(_work, _watch).WaitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        while (TryDequeue(out var job))
        {
            job.Fail(NotActive());
        }

        if (_store is not null)
        {
            await _store.DisposeAsync();
        }

        _stop.Dispose();
    }

    private static BackEndUnavailableException NotActive() => new("The account is not active any more.");

    private static void Ignore(Exception exception)
    {
        // Nobody waits for this one. The next round tries again.
    }

    private void Enqueue(JobPriority priority, Job job)
    {
        lock (_gate)
        {
            if (!_isClosed)
            {
                _jobs.Enqueue(job, (priority, _number++));
                _signal.Release();
                return;
            }
        }

        // Whoever found the account a moment before it was closed must not wait for ever.
        job.Fail(NotActive());
    }

    private bool TryDequeue(out Job job)
    {
        lock (_gate)
        {
            return _jobs.TryDequeue(out job!, out _);
        }
    }

    private async Task WorkAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            if (TryDequeue(out var job))
            {
                if (!job.IsAbandoned())
                {
                    await RunAsync(job);
                }
            }
            else if (_reader.HasGaps && (_store is { IsConnected: true } || (_reader.IsLookingForTrouble && _lastFailure is null)) && _storage.Level == StorageLevel.Normal)
            {
                // Nothing else to do: fetch older mail, one step at a time, so that whoever comes does not wait for long.
                await RunAsync(new((store, services) => _reader.ReadOlderAsync(store, services, folderId: null, _stop.Token), Ignore));
                Activity = _reader.HasGaps || Activity.Sync != "backfilling" ? Activity : new("live");
                if (_store is not { IsConnected: true })
                {
                    await Task.Delay(AfterTrouble, _stop.Token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                }
            }
            else
            {
                await _signal.WaitAsync(_stop.Token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }
        }
    }

    private async Task RunAsync(Job job)
    {
        try
        {
            var store = await ConnectAsync(job.NeedsFreshConnection);
            await using var scope = _scopes.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<DataScope>().Bind(new SystemScope(Scope));
            try
            {
                await job.Work(store, scope.ServiceProvider);
            }
            catch (FolderChangedException)
            {
                // What was known about the folder is out of date. Read it, and let the caller decide. A folder that can never be opened
                // looks the same, so this happens once in a while and otherwise with the next round.
                _reader.Forget();
                if (_clock.GetUtcNow() >= _nextRepeat)
                {
                    _nextRepeat = _clock.GetUtcNow() + WatchInterval;
                    RequestSync();
                }

                throw;
            }
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            if (exception is not (BackEndUnavailableException or BackEndRefusedException or CredentialRefusedException or FolderChangedException
                or ResourceNotFoundException or DbException or OperationCanceledException))
            {
                LogUnexpected(exception, Scope.AccountId.Value);
            }

            job.Fail(exception);
        }
    }

    private bool TakeRenewal()
    {
        lock (_gate)
        {
            var isWanted = _isRenewalWanted;
            _isRenewalWanted = false;
            return isWanted;
        }
    }

    /// <summary>The open connection, or a new one. After a failure it is not tried again at once, so that callers do not queue up for it.</summary>
    private async Task<IMailStore> ConnectAsync(bool needsFresh)
    {
        if (_store is { IsConnected: true } && !(needsFresh && (_clock.GetUtcNow() - _openedAt >= FreshFor || TakeRenewal())))
        {
            return _store;
        }

        if (_store is not null)
        {
            await _store.DisposeAsync();
            _store = null;
        }

        if (_lastFailure is not null && _clock.GetUtcNow() < _nextAttempt)
        {
            throw new BackEndUnavailableException("The mail server could not be reached a moment ago.", _lastFailure);
        }

        try
        {
            var store = await OpenAsync();
            (_store, _openedAt, _failures, _lastFailure) = (store, _clock.GetUtcNow(), 0, null);
            Activity = Activity.Connection == "active" ? Activity : new(_reader.HasGaps ? "backfilling" : "live");
            return store;
        }
        catch (Exception exception) when (exception is BackEndUnavailableException or BackEndRefusedException or CredentialRefusedException)
        {
            var pause = exception is CredentialRefusedException ? AfterRefusal
                : TimeSpan.FromTicks(Math.Min(LongestPause.Ticks, ShortestPause.Ticks << Math.Min(_failures, 9)));
            (_failures, _nextAttempt, _lastFailure) = (_failures + 1, _clock.GetUtcNow() + pause, exception);
            Activity = new("reconnecting", "unavailable", exception is BackEndUnavailableException ? "back-end-unreachable" : "back-end-fault",
                Activity.Since ?? _clock.GetUtcNow());
            LogConnection(Scope.AccountId.Value, exception.Message);
            throw;
        }
    }

    private async Task<IMailStore> OpenAsync()
    {
        await using var scope = _scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        services.GetRequiredService<DataScope>().Bind(new SystemScope(Scope));
        var credential = await services.GetRequiredService<IBackEndCredentialProvider>().FindAsync(Scope, _stop.Token)
            ?? throw new CredentialRefusedException("There is no app password for this account any more.");
        if (!await _refusals.MayTryAsync(Scope, credential.GrantId, _stop.Token))
        {
            throw new CredentialRefusedException("The mail server has refused the app password, and nobody has confirmed it since.");
        }

        var store = _stores.Create();
        try
        {
            await store.ConnectAsync(credential, _stop.Token);
            return store;
        }
        catch (CredentialRefusedException)
        {
            await store.DisposeAsync();

            // Asked at once, so that the sessions of somebody whose access has ended do not go on for minutes.
            _refusals.Note(credential.GrantId);
            await _refusals.MayTryAsync(Scope, credential.GrantId, _stop.Token);
            throw;
        }
        catch
        {
            await store.DisposeAsync();
            throw;
        }
    }

    /// <summary>Waits for news on a connection of its own. At least once a minute all folders are compared.</summary>
    private async Task WatchAsync()
    {
        var pause = ShortestPause;
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                await using var store = await OpenAsync();
                pause = ShortestPause;
                while (true)
                {
                    // The first call returns at once, after the connection has begun to see changes.
                    await store.WaitForChangeAsync(WatchInterval, _stop.Token);
                    _stop.Token.ThrowIfCancellationRequested();
                    RequestSync();
                }
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                pause = exception is CredentialRefusedException ? AfterRefusal : pause;
                await Task.Delay(pause, _stop.Token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                pause = TimeSpan.FromTicks(Math.Min(LongestPause.Ticks, pause.Ticks * 2));
            }
        }
    }

    [LoggerMessage(710, LogLevel.Warning, "Account {AccountId} cannot connect: {Reason}", EventName = "BackEndUnavailable")]
    private partial void LogConnection(Guid accountId, string reason);

    [LoggerMessage(711, LogLevel.Error, "Work of account {AccountId} failed unexpectedly.")]
    private partial void LogUnexpected(Exception exception, Guid accountId);

    private sealed record Job(Func<IMailStore, IServiceProvider, Task> Work, Action<Exception> Fail, Func<bool>? HasGone = null, bool NeedsFreshConnection = false)
    {
        public bool IsAbandoned() => HasGone?.Invoke() == true;
    }
}
