namespace Cowlook.Rendering.Mime;

/// <summary>A piece of the body in reading order.</summary>
/// <param name="TextAlternative">The plain text a sender supplied for this piece and the ones that follow it.</param>
/// <param name="HasSharedAlternative">The text of an earlier piece already covers this one.</param>
internal sealed record BodySegment(MimeNode Part, MimeNode? TextAlternative = null, bool HasSharedAlternative = false)
{
    public bool IsHtml => Part.MediaType == "text/html";
}
