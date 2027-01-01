namespace Cowlook.Core.Rendering;

/// <summary>How addresses of cowlook in the text of an editor are turned into references of a mail.</summary>
public sealed record OutgoingHtmlOptions
{
    public static OutgoingHtmlOptions Default { get; } = new();

    /// <summary>
    /// The public addresses of cowlook. An address below one of them, or a relative one, never leaves the server: it becomes a cid
    /// reference or is removed.
    /// </summary>
    public IEnumerable<Uri> PublicUrls { get; init; } = [];

    /// <summary>False takes every picture out and leaves its description, for a text that leaves without files and is not asked for.</summary>
    public bool AllowsPictures { get; init; } = true;

    /// <summary>Returns the content id for an image address the editor shows, or null if it is not a known image.</summary>
    public Func<string, string?>? ContentIdOf { get; init; }
}
