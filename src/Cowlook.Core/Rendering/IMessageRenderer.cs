namespace Cowlook.Core.Rendering;

/// <summary>
/// Turns mail into a document for the sandboxed mail frame. The work is bound to the processor, cannot be cancelled and never
/// throws because of what a sender wrote. A host runs it on its render pool under a watchdog (10-security, 3.5).
/// </summary>
public interface IMessageRenderer
{
    /// <param name="message">The raw message. It has to be seekable and is left open.</param>
    RenderedMessage Render(Stream message, RenderOptions options);

    RenderedBody RenderBody(RenderInput input, RenderOptions options);
}
