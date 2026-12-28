using Cowlook.Core.Rendering;

namespace Cowlook.Rendering.Html;

/// <summary>Resolves cid addresses and remembers which images a body shows.</summary>
internal sealed class InlineImages(PipelineRequest request)
{
    private readonly Dictionary<string, string?> _addresses = new(StringComparer.Ordinal);
    private readonly List<InlineImage> _used = [];
    private readonly List<string> _contentIds = [];

    public IReadOnlyList<InlineImage> Used => _used;

    public IReadOnlyList<string> ContentIds => _contentIds;

    /// <summary>The address to write for a content id: the one of the host for display, the cid itself in outgoing mail.</summary>
    public string? Resolve(string contentId)
    {
        if (_addresses.TryGetValue(contentId, out var known))
        {
            return known;
        }

        InlineImage? image = null;
        var isKnown = request.Images is null || request.Images.TryGetValue(contentId, out image);
        var address = !isKnown ? null
            : request.IsOutgoing ? UrlPolicy.WriteContentId(image?.ContentId ?? contentId)
            : image is null ? null
            : HostAddress.AskAddress(request.InlineImageUrl, image);
        _addresses.Add(contentId, address);
        if (address is not null)
        {
            _contentIds.Add(contentId);
            if (image is not null && !_used.Contains(image))
            {
                _used.Add(image);
            }
        }

        return address;
    }

    /// <summary>Hands an image inside a data address to the caller, who sends it as a part of its own.</summary>
    public string? ResolveData(string address)
    {
        if (request.EmbedImage is null)
        {
            return UrlPolicy.ReadDataImage(address);
        }

        if (!UrlPolicy.ReadDataImage(address, out var mediaType, out var content))
        {
            return null;
        }

        var contentId = request.EmbedImage(mediaType, content);
        _contentIds.Add(contentId);
        return _addresses[contentId] = UrlPolicy.WriteContentId(contentId);
    }
}
