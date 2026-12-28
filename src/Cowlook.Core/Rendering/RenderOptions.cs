namespace Cowlook.Core.Rendering;

/// <summary>What the host decides about one rendition for the mail frame.</summary>
public sealed record RenderOptions
{
    /// <summary>
    /// The only address prefix the frame may load images from, for example https://mail.example/api/v1/images/.
    /// Absolute, because it goes into the content security policy of the frame.
    /// </summary>
    public required string ImageSource { get; init; }

    /// <summary>The address of an inline image. Null leaves the image out.</summary>
    public required Func<InlineImage, string?> InlineImageUrl { get; init; }

    /// <summary>
    /// The proxied address of remote content. Null, here or as an answer, blocks it: the HTML then carries the number of the
    /// reference, and the browser can fill in an address later without a new rendition.
    /// </summary>
    public Func<RemoteReference, string?>? RemoteImageUrl { get; init; }

    /// <summary>Shows the text of the message, for users and operators who prefer it.</summary>
    public bool TextOnly { get; init; }
}
