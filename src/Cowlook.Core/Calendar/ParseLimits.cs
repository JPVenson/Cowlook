namespace Cowlook.Core.Calendar;

/// <summary>Bounds for text from servers and from mail. Such text is untrusted.</summary>
/// <param name="MaxLength">Characters of the whole text.</param>
/// <param name="MaxLineLength">Characters of one line after unfolding. Photos and attachments are single lines.</param>
public sealed record ParseLimits(int MaxLength, int MaxLines, int MaxLineLength, int MaxComponents, int MaxDepth)
{
    /// <summary>For resources of a server: 2 MiB.</summary>
    public static readonly ParseLimits Stored = new(2 * 1024 * 1024, 50_000, 2 * 1024 * 1024, 5_000, 8);

    /// <summary>For the calendar part of a message: 256 KiB (D-111).</summary>
    public static readonly ParseLimits Mail = new(256 * 1024, 10_000, 128 * 1024, 500, 8);

    /// <summary>For a whole calendar from the web, before it is split into its entries.</summary>
    public static readonly ParseLimits Feed = new(10 * 1024 * 1024, 500_000, 2 * 1024 * 1024, 100_000, 8);
}
