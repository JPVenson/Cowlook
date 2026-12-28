using Cowlook.Core.Rendering;

namespace Cowlook.Rendering.Html;

/// <summary>Keeps addresses of cowlook out of outgoing mail.</summary>
internal sealed class OutgoingAddresses(OutgoingHtmlOptions options)
{
    private readonly Uri? _public = options.PublicUrl is null ? null
        : Uri.TryCreate(options.PublicUrl, UriKind.Absolute, out var uri) && uri is { Scheme: "http" or "https" } ? uri
        : throw new HostAddressException("The public address of cowlook has to be an absolute web address.");

    /// <summary>The content id behind an image address of the editor.</summary>
    public string? ContentIdOf(string address) =>
        HostAddress.Ask(options.ContentIdOf, address) is { } id && UrlPolicy.IsContentId(id) ? id : null;

    public bool IsOwn(Uri address) => _public is not null && UrlPolicy.IsBelow(address, _public);
}
