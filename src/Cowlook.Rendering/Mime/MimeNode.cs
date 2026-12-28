using MimeKit;

namespace Cowlook.Rendering.Mime;

/// <summary>One entity in the structure of a message. It knows where its content is and holds none of it.</summary>
internal sealed class MimeNode
{
    /// <summary>The part specifier of IMAP. Empty for the outermost multipart, which has none.</summary>
    public required string PartId { get; init; }

    public required MimeNode? Parent { get; init; }

    /// <summary>In lower case, such as text/plain.</summary>
    public required string MediaType { get; init; }

    public required ContentType ContentType { get; init; }

    public required PartHeaders Headers { get; init; }

    public MimeNodeKind Kind { get; init; }

    public List<MimeNode> Children { get; } = [];

    public long ContentStart { get; set; }

    public long ContentEnd { get; set; }

    public int Lines { get; set; }

    public string? FileName => Headers.Disposition?.FileName ?? ContentType.Name;

    /// <summary>Every disposition but inline means an attachment, also an unknown one (RFC 2183, 2.8).</summary>
    public bool IsAttachment => Headers.Disposition is { } disposition
        && !disposition.Disposition.Equals(ContentDisposition.Inline, StringComparison.OrdinalIgnoreCase);

    public string? Parameter(string name) => ContentType.Parameters[name]?.Trim();
}
