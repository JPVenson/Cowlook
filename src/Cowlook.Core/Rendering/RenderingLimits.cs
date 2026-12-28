namespace Cowlook.Core.Rendering;

/// <summary>What a host has to know before it fetches or caches a body. The other budgets are internal to the pipeline.</summary>
public static class RenderingLimits
{
    /// <summary>
    /// Part of every cache key. It rises with every change of the allow-lists, the budgets, the reset style, the colour rule
    /// and the versions of the parsing libraries.
    /// </summary>
    public const int PipelineVersion = 1;

    /// <summary>A larger HTML part is not parsed. Fetching one byte more is enough to learn that.</summary>
    public const int MaxHtmlBytes = 2 * 1024 * 1024;

    /// <summary>A larger text part is cut.</summary>
    public const int MaxTextBytes = 1024 * 1024;

    public const int MaxPreviewLength = 255;

    public const int MaxMimeDepth = 32;

    public const int MaxParts = 1000;
}
