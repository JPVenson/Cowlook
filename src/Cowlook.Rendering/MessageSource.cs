using Cowlook.Core.Rendering;
using Cowlook.Rendering.Mime;

namespace Cowlook.Rendering;

/// <summary>A raw message with its structure read. Content is read when it is asked for.</summary>
internal sealed class MessageSource
{
    private readonly Stream _message;
    private readonly MimeStructure _structure;
    private readonly BodySelection _selection;

    private MessageSource(Stream message)
    {
        _message = message;
        _structure = MimeStructureReader.Read(message);
        _selection = BodySelection.Read(_structure);
    }

    /// <summary>Not even the first entity could be read.</summary>
    public bool IsUnreadable => _structure is { Root: null, IsTruncated: true };

    public BodySelection Selection => _selection;

    public static MessageSource Read(Stream message) => new(message);

    public static IReadOnlyDictionary<string, InlineImage> ById(IEnumerable<InlineImage> images)
    {
        // The first image of an id counts. Ids are compared without case, because senders are careless about it.
        var result = new Dictionary<string, InlineImage>(StringComparer.OrdinalIgnoreCase);
        foreach (var image in images)
        {
            result.TryAdd(image.ContentId, image);
        }

        return result;
    }

    public IReadOnlyList<BodyRenderer.Piece> ReadPieces() => [.. _selection.Segments.Select(segment => new BodyRenderer.Piece(
        ReadBody(segment.Part), segment.TextAlternative is null ? null : ReadBody(segment.TextAlternative), segment.HasSharedAlternative))];

    /// <summary>The images that may be shown. An image under a wrong type is recognised, anything else is left out.</summary>
    public IReadOnlyDictionary<string, InlineImage> ReadImages() => ById(_selection.Attachments
        .Where(node => node.Kind == MimeNodeKind.Part && node.Headers.ContentId is not null)
        .Select(node => (Node: node, Type: PartContent.DetectImage(_message, node)))
        .Where(item => item.Type is not null)
        .Select(item => new InlineImage(item.Node.PartId, item.Node.Headers.ContentId!, item.Type!)));

    public Stream? OpenPart(string partId)
    {
        var node = _structure.All().FirstOrDefault(node => node.PartId == partId && node.Kind != MimeNodeKind.Multipart);
        return node is null ? null : PartContent.Open(_message, node);
    }

    /// <summary>Lists what is left beside the body. Before it was rendered, the images of a related group count as shown.</summary>
    public MessageContent ToContent(RenderedBody? body) => new()
    {
        Attachments = [.. _selection.Attachments.Select(node => new MessageAttachment(
            node.PartId, AttachmentName.Create(node), MediaTypeOf(node), PartContent.EstimateSize(node), node.Headers.ContentId,
            body is null ? _selection.Related.Contains(node) && !node.IsAttachment : body.InlinePartIds.Contains(node.PartId),
            node.Kind == MimeNodeKind.Message))],
        Invitation = _selection.Invitation,
        IsSigned = _selection.IsSigned,
        IsEncrypted = _selection.IsEncrypted,
        IsTruncated = _structure.IsTruncated
    };

    private BodyPart ReadBody(MimeNode node)
    {
        var kind = node.MediaType == "text/html" ? BodyKind.Html
            : node.Parameter("format")?.Equals("flowed", StringComparison.OrdinalIgnoreCase) == true ? BodyKind.FlowedText
            : BodyKind.PlainText;
        var limit = kind == BodyKind.Html ? RenderingLimits.MaxHtmlBytes : RenderingLimits.MaxTextBytes;
        return new(PartContent.Read(_message, node, limit + 1), kind, node.ContentType.Charset,
            node.Parameter("delsp")?.Equals("yes", StringComparison.OrdinalIgnoreCase) == true);
    }

    private static string MediaTypeOf(MimeNode node) =>
        node.MediaType.Length <= 127 && node.MediaType.All(c => char.IsAsciiLetterOrDigit(c) || c is '/' or '-' or '+' or '.' or '_')
            ? node.MediaType
            : "application/octet-stream";
}
