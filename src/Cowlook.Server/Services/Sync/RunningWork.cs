namespace Cowlook.Server.Services.Sync;

/// <summary>Work of which there is one at a time for each key. Whoever asks for it meanwhile gets the one that is running.</summary>
/// <remarks>
/// A concurrent dictionary is not enough: work that ends before <c>GetOrAdd</c> has stored it cannot take itself out, and then nothing
/// starts for its key any more.
/// </remarks>
internal sealed class RunningWork<TKey>
    where TKey : notnull
{
    private readonly Dictionary<TKey, Task> _running = [];
    private readonly Lock _gate = new();

    /// <summary>Starts the work on another thread, unless it is running.</summary>
    public Task GetOrStart(TKey key, Func<Task> work)
    {
        lock (_gate)
        {
            if (_running.TryGetValue(key, out var running))
            {
                return running;
            }

            // It cannot take its entry out before the entry is there, because that needs the same lock.
            return _running[key] = Task.Run(async () =>
            {
                try
                {
                    await work();
                }
                finally
                {
                    lock (_gate)
                    {
                        _running.Remove(key);
                    }
                }
            });
        }
    }
}
