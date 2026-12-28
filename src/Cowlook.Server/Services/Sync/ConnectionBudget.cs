namespace Cowlook.Server.Services.Sync;

/// <summary>
/// How many connections to the mail server all mailboxes together may have. The server has a limit for everybody, phones and other programs
/// included, and cowlook must not take all of it (D-16).
/// </summary>
internal sealed class ConnectionBudget(int limit, TimeProvider clock)
{
    private readonly Lock _gate = new();
    private readonly LinkedList<TaskCompletionSource<Slot>> _waiting = new();
    private int _used;
    private DateTimeOffset? _lastWait;

    /// <summary>Somebody waits. Whoever hears it asks somebody else to give up a connection.</summary>
    public event Action? Wanted;

    public int Limit => limit;

    public int Used
    {
        get
        {
            lock (_gate)
            {
                return _used;
            }
        }
    }

    /// <summary>Whether somebody waits right now.</summary>
    public bool IsWanted
    {
        get
        {
            lock (_gate)
            {
                return _waiting.Count != 0;
            }
        }
    }

    /// <summary>When a connection was missing last.</summary>
    public DateTimeOffset? LastWait
    {
        get
        {
            lock (_gate)
            {
                return _lastWait;
            }
        }
    }

    /// <summary>A connection that only waits for news. A tenth stays free for work, and without one an account is looked at now and then.</summary>
    public IDisposable? TryTakeForWatching()
    {
        lock (_gate)
        {
            return _used < limit - Math.Max(1, limit / 10) ? Take() : null;
        }
    }

    /// <summary>A connection somebody needs now.</summary>
    /// <returns>What gives it back, or null if none became free in time.</returns>
    public async Task<IDisposable?> TakeAsync(TimeSpan patience, CancellationToken cancellationToken)
    {
        var turn = new TaskCompletionSource<Slot>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_gate)
        {
            if (_used < limit)
            {
                return Take();
            }

            _waiting.AddLast(turn);
            _lastWait = clock.GetUtcNow();
        }

        Wanted?.Invoke();
        try
        {
            return await turn.Task.WaitAsync(patience, clock, cancellationToken);
        }
        catch (Exception exception) when (exception is TimeoutException or OperationCanceledException)
        {
            lock (_gate)
            {
                _waiting.Remove(turn);
            }

            // It may have come in the very last moment.
            if (turn.Task.IsCompletedSuccessfully)
            {
                (await turn.Task).Dispose();
            }

            cancellationToken.ThrowIfCancellationRequested();
            return null;
        }
    }

    private Slot Take()
    {
        _used++;
        return new(this);
    }

    private void Return()
    {
        lock (_gate)
        {
            if (_waiting.First is { } next)
            {
                _waiting.RemoveFirst();
                next.Value.SetResult(new(this));
                return;
            }

            _used--;
        }
    }

    private sealed class Slot(ConnectionBudget budget) : IDisposable
    {
        private int _isReturned;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _isReturned, 1) == 0)
            {
                budget.Return();
            }
        }
    }
}
