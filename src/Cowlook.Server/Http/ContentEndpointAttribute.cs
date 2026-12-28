namespace Cowlook.Server.Http;

/// <summary>
/// Marks an address that a browser opens by itself, as a picture or a download. It cannot send the headers of the API, so the
/// session and what the browser says about the origin have to be enough. Such an address only reads.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
internal sealed class ContentEndpointAttribute : Attribute;
