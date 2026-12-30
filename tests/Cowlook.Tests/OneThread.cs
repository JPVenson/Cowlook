using System.Collections.Concurrent;

namespace Cowlook.Tests;

/// <summary>
/// Runs a test as a browser runs cowlook: everything on one thread. Without it the second one of two that wait for the same thing goes on
/// on another thread, beside the first.
/// </summary>
internal sealed class OneThread : SynchronizationContext
{
    private readonly BlockingCollection<(SendOrPostCallback Work, object? State)> _work = [];

    public static Task RunAsync(Func<Task> test) => Task.Run(() =>
    {
        var thread = new OneThread();
        SetSynchronizationContext(thread);
        try
        {
            var running = test();
            running.ContinueWith(_ => thread._work.CompleteAdding(), CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            foreach (var (work, state) in thread._work.GetConsumingEnumerable())
            {
                work(state);
            }

            running.GetAwaiter().GetResult();
        }
        finally
        {
            SetSynchronizationContext(null);
        }
    });

    public override void Post(SendOrPostCallback d, object? state)
    {
        try
        {
            _work.Add((d, state));
        }
        catch (InvalidOperationException)
        {
            // The test is over. Nobody waits for what a service still does then.
        }
    }
}
