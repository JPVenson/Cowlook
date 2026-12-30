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

    /// <summary>
    /// The address of the host that writes a message for a link of the kind <c>mailto:</c>, which it gets as a whole. Null leaves such links to
    /// the browser. The tooltip shows the link as it was in any case.
    /// </summary>
    public Func<string, string>? MailLink { get; init; }

    /// <summary>Where a link leads that does not lead where it seems to: gets its address, the text it has, and what is wrong with it. Null leaves it alone.</summary>
    public Func<string, string, LinkWarningReason, string>? WarnedLink { get; init; }

    /// <summary>Shows the text of the message, for users and operators who prefer it.</summary>
    public bool TextOnly { get; init; }

    /// <summary>Leaves the text of links and takes away where they lead, for a message nobody has let in yet.</summary>
    public bool WithoutLinks { get; init; }
}
