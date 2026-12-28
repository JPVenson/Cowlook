namespace Cowlook.Rendering.Html;

/// <summary>For whom a body is prepared (10-security, 3.11).</summary>
internal enum RenderProfile
{
    /// <summary>The sandboxed frame. The only one that yields a document and takes the display steps.</summary>
    Read,

    /// <summary>A quote the user wants to edit. The strictest one, because it enters the page itself.</summary>
    EditorQuote,

    /// <summary>What the editor produced.</summary>
    OutgoingBody,

    /// <summary>The original below a reply, and the last pass before a message is sent.</summary>
    OutgoingQuote
}
