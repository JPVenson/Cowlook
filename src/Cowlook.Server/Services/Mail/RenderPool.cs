using Cowlook.Core.Rendering;

namespace Cowlook.Server.Services.Mail;

/// <summary>
/// Renders mail of strangers away from the requests: no more at once than there are processors, and never for longer than a
/// few seconds. Whatever takes longer is shown as text.
/// </summary>
internal sealed partial class RenderPool(IMessageRenderer renderer, ILogger<RenderPool> logger) : IDisposable
{
    private static readonly TimeSpan TimeLimit = TimeSpan.FromSeconds(10);
    private readonly SemaphoreSlim _slots = new(Environment.ProcessorCount);

    public async Task<RenderedMessage> RenderAsync(Stream message, RenderOptions options, CancellationToken cancellationToken)
    {
        await _slots.WaitAsync(cancellationToken);
        try
        {
            // Read into memory, because after a time-out the work still goes on while the caller closes its file.
            var copy = new MemoryStream();
            await message.CopyToAsync(copy, cancellationToken);
            try
            {
                return await Task.Run(() => renderer.Render(copy, options), CancellationToken.None).WaitAsync(TimeLimit, cancellationToken);
            }
            catch (TimeoutException)
            {
                LogTimeout();
                var second = new MemoryStream(copy.ToArray());
                return await Task.Run(() => renderer.Render(second, options with { TextOnly = true }), CancellationToken.None).WaitAsync(TimeLimit, cancellationToken);
            }
        }
        finally
        {
            _slots.Release();
        }
    }

    public void Dispose() => _slots.Dispose();

    [LoggerMessage(741, LogLevel.Warning, "A message took too long to render and is shown as text.", EventName = "RenderTimeout")]
    private partial void LogTimeout();
}
