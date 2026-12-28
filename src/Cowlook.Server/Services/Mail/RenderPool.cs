using System.Threading.RateLimiting;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Rendering;

namespace Cowlook.Server.Services.Mail;

/// <summary>
/// Renders mail of strangers away from the requests: only a few at once, half of them for one person, and never for longer than a
/// few seconds. Whatever takes longer is shown as text.
/// </summary>
internal sealed partial class RenderPool : IDisposable
{
    private static readonly TimeSpan TimeLimit = TimeSpan.FromSeconds(10);

    // Not the number of processors: on a large machine that would be more than the memory of a small container.
    private static readonly int Slots = Math.Clamp(Environment.ProcessorCount, 1, 4);

    private readonly SemaphoreSlim _slots = new(Slots);
    private readonly PartitionedRateLimiter<PrincipalId> _shares = PartitionedRateLimiter.Create<PrincipalId, PrincipalId>(person =>
        RateLimitPartition.GetConcurrencyLimiter(person, _ => new() { PermitLimit = Math.Max(1, Slots / 2), QueueLimit = int.MaxValue }));

    private readonly IMessageRenderer _renderer;
    private readonly ILogger<RenderPool> _logger;

    public RenderPool(IMessageRenderer renderer, ILogger<RenderPool> logger) => (_renderer, _logger) = (renderer, logger);

    /// <param name="open">
    /// Opens the message. The work gets a stream of its own, because after a time-out it still goes on. A message can be large, so nobody
    /// reads it into memory.
    /// </param>
    public async Task<RenderedMessage> RenderAsync(PrincipalId person, Func<Task<FileStream>> open, RenderOptions options, CancellationToken cancellationToken)
    {
        using var share = await _shares.AcquireAsync(person, 1, cancellationToken);
        await _slots.WaitAsync(cancellationToken);
        try
        {
            try
            {
                return await RunAsync(await open(), options).WaitAsync(TimeLimit, cancellationToken);
            }
            catch (TimeoutException)
            {
                LogTimeout();
                return await RunAsync(await open(), options with { TextOnly = true }).WaitAsync(TimeLimit, cancellationToken);
            }
        }
        finally
        {
            _slots.Release();
        }
    }

    public void Dispose()
    {
        _slots.Dispose();
        _shares.Dispose();
    }

    private Task<RenderedMessage> RunAsync(FileStream message, RenderOptions options) => Task.Run(() =>
    {
        using (message)
        {
            return _renderer.Render(message, options);
        }
    }, CancellationToken.None);

    [LoggerMessage(741, LogLevel.Warning, "A message took too long to render and is shown as text.", EventName = "RenderTimeout")]
    private partial void LogTimeout();
}
