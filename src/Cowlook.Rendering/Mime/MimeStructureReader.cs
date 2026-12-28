using System.Globalization;
using Cowlook.Core.Rendering;
using MimeKit;

namespace Cowlook.Rendering.Mime;

/// <summary>
/// Reads the structure of a message in one pass and keeps positions instead of content, so that the memory depends on the
/// number of parts alone. Parts deeper than the limit arrive as one part, and reading stops after the last permitted one.
/// </summary>
internal sealed class MimeStructureReader : MimeReader
{
    /// <summary>
    /// The library stops at 32 KiB and then refuses the whole message. The recipients of a message to 500 people already take
    /// more, and cowlook sends such messages.
    /// </summary>
    private const int MaxHeaderLength = 256 * 1024;

    private readonly Stack<MimeNode> _open = new();
    private PartHeaders _headers = new();
    private MimeNode? _root;
    private int _parts;

    private MimeStructureReader(Stream stream)
        : base(new ParserOptions { MaxMimeDepth = RenderingLimits.MaxMimeDepth, MaxHeaderLength = MaxHeaderLength }, stream)
    {
    }

    /// <summary>Reads the whole stream. What a sender wrote never makes it fail.</summary>
    public static MimeStructure Read(Stream message)
    {
        if (!message.CanSeek)
        {
            throw new ArgumentException("The message has to be seekable.", nameof(message));
        }

        message.Position = 0;
        var reader = new MimeStructureReader(message);
        var isTruncated = false;
        try
        {
            reader.ReadMessage();
        }
        catch (Exception exception) when (exception is not (IOException or ObjectDisposedException or OutOfMemoryException))
        {
            // Too many parts, a field beyond the limit, or something the library did not expect. What was read so far counts.
            isTruncated = true;
            reader.Close(message.Length);
        }

        return new(reader._root, isTruncated);
    }

    protected override void OnHeadersBegin(long beginOffset, int beginLineNumber, CancellationToken cancellationToken) =>
        _headers = new();

    protected override void OnHeaderRead(Header header, int beginLineNumber, CancellationToken cancellationToken) =>
        _headers.Add(header);

    protected override void OnMimePartBegin(ContentType contentType, long beginOffset, int beginLineNumber, CancellationToken cancellationToken) =>
        Open(contentType, MimeNodeKind.Part);

    protected override void OnMultipartBegin(ContentType contentType, long beginOffset, int beginLineNumber, CancellationToken cancellationToken) =>
        Open(contentType, MimeNodeKind.Multipart);

    protected override void OnMessagePartBegin(ContentType contentType, long beginOffset, int beginLineNumber, CancellationToken cancellationToken) =>
        Open(contentType, MimeNodeKind.Message);

    protected override void OnMimePartContentBegin(long beginOffset, int beginLineNumber, CancellationToken cancellationToken) =>
        _open.Peek().ContentStart = beginOffset;

    protected override void OnMimePartContentEnd(long beginOffset, int beginLineNumber, long endOffset, int lines,
        NewLineFormat? newLineFormat, CancellationToken cancellationToken)
    {
        _open.Peek().ContentEnd = endOffset;
        _open.Peek().Lines = lines;
    }

    protected override void OnMimePartEnd(ContentType contentType, long beginOffset, int beginLineNumber, long headersEndOffset,
        long endOffset, int lines, CancellationToken cancellationToken) => _open.Pop();

    protected override void OnMultipartEnd(ContentType contentType, long beginOffset, int beginLineNumber, long headersEndOffset,
        long endOffset, int lines, CancellationToken cancellationToken) => _open.Pop();

    protected override void OnMessagePartEnd(ContentType contentType, long beginOffset, int beginLineNumber, long headersEndOffset,
        long endOffset, int lines, CancellationToken cancellationToken)
    {
        var node = _open.Pop();
        (node.ContentStart, node.ContentEnd, node.Lines) = (Math.Min(headersEndOffset, endOffset), endOffset, lines);
    }

    private void Open(ContentType contentType, MimeNodeKind kind)
    {
        if (++_parts > RenderingLimits.MaxParts)
        {
            throw new TooManyPartsException();
        }

        _open.TryPeek(out var parent);
        var node = new MimeNode
        {
            PartId = CreateId(parent, kind),
            Parent = parent,
            MediaType = $"{contentType.MediaType}/{contentType.MediaSubtype}".ToLowerInvariant(),
            ContentType = contentType,
            Headers = _headers,
            Kind = kind
        };
        parent?.Children.Add(node);
        _root ??= node;
        _open.Push(node);
    }

    /// <summary>
    /// Numbers the parts the way IMAP does (RFC 9051, 6.4.5.1): a multipart that is a whole message has no number of its own,
    /// and any other content of a message is its part 1.
    /// </summary>
    private static string CreateId(MimeNode? parent, MimeNodeKind kind)
    {
        if (parent is { Kind: MimeNodeKind.Multipart })
        {
            var number = (parent.Children.Count + 1).ToString(CultureInfo.InvariantCulture);
            return parent.PartId.Length == 0 ? number : parent.PartId + "." + number;
        }

        var prefix = parent?.PartId ?? "";
        return kind == MimeNodeKind.Multipart ? prefix : prefix.Length == 0 ? "1" : prefix + ".1";
    }

    private void Close(long length)
    {
        while (_open.TryPop(out var node))
        {
            if (node.Kind == MimeNodeKind.Part && node.ContentEnd == 0)
            {
                node.ContentEnd = node.ContentStart == 0 ? 0 : length;
            }
        }
    }

    private sealed class TooManyPartsException : Exception;
}
