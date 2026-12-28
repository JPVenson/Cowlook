using Cowlook.Core.Rendering;

namespace Cowlook.Rendering.Html;

/// <summary>Ends a run of the pipeline with a state. It never leaves this assembly.</summary>
internal sealed class RenderAbortException(RenderState state, Exception? inner = null)
    : Exception($"The body is {state}.", inner)
{
    public RenderState State { get; } = state;
}
