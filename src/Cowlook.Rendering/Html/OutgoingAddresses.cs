using Cowlook.Core.Rendering;

namespace Cowlook.Rendering.Html;

/// <summary>Keeps addresses of cowlook out of outgoing mail.</summary>
internal sealed class OutgoingAddresses(OutgoingHtmlOptions options)
{
    private readonly Uri[] _public = [.. options.PublicUrls.Select(url => url is { IsAbsoluteUri: true, Scheme: "http" or "https" } ? url
        : throw new HostAddressException("The public address of cowlook has to be an absolute web address."))];

    public bool AllowsPictures => options.AllowsPictures;

    /// <summary>The content id behind an image address of the editor.</summary>
    public string? ContentIdOf(string address) =>
        HostAddress.Ask(options.ContentIdOf, address) is { } id && UrlPolicy.IsContentId(id) ? id : null;

    public bool IsOwn(Uri address) => Array.Exists(_public, own => UrlPolicy.IsBelow(address, own));
}
