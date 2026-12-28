namespace Cowlook.Core.Rendering;

/// <summary>The two forms of a quoted original (D-76).</summary>
public enum QuoteRendition
{
    /// <summary>
    /// The opaque block. The server appends it when the message is sent; the editor never holds it. Style elements, remote
    /// addresses and cid references stay as the sender wrote them.
    /// </summary>
    Attached,

    /// <summary>
    /// "Edit quoted text": a stricter fragment for the editor. Inline styles only, no identifiers, no remote images.
    /// </summary>
    Editor
}
