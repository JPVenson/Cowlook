using MimeKit;
using MimeKit.Utils;

namespace Cowlook.Rendering.Mime;

/// <summary>The few header fields of an entity that the structure needs. All others are read and forgotten.</summary>
internal sealed class PartHeaders
{
    public ContentEncoding Encoding { get; private set; }

    public ContentDisposition? Disposition { get; private set; }

    /// <summary>Without angle brackets.</summary>
    public string? ContentId { get; private set; }

    /// <summary>Of an embedded message, which is named after it.</summary>
    public string? Subject { get; private set; }

    /// <summary>The first field of a name counts.</summary>
    public void Add(Header header)
    {
        switch (header.Id)
        {
            case HeaderId.ContentTransferEncoding when Encoding == ContentEncoding.Unspecified:
                Encoding = MimeUtils.TryParse(header.Value, out ContentEncoding encoding) ? encoding : ContentEncoding.Unspecified;
                break;
            case HeaderId.ContentDisposition when Disposition is null:
                Disposition = ContentDisposition.TryParse(header.RawValue, out var disposition) ? disposition : null;
                break;
            case HeaderId.ContentId when ContentId is null:
                ContentId = header.Value.Trim().Trim('<', '>') is { Length: > 0 and <= 256 } id ? id : null;
                break;
            case HeaderId.Subject when Subject is null:
                Subject = header.Value;
                break;
        }
    }
}
