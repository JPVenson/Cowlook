namespace Cowlook.Core.Rendering;

public enum RenderState
{
    Ok,

    /// <summary>The body exceeds <see cref="RenderingLimits.MaxHtmlBytes"/> and was not parsed.</summary>
    TooLarge,

    /// <summary>Another budget was exceeded.</summary>
    TooComplex,

    /// <summary>The result did not pass its own verification.</summary>
    Unsafe,

    /// <summary>The message has no body that can be shown.</summary>
    Empty,

    /// <summary>The message could not be read at all.</summary>
    Failed
}
