using System.Net;

namespace Cowlook.Core.Configuration;

/// <summary>What may be shown and fetched for a message.</summary>
/// <param name="TextOnly">Shows every message as text.</param>
/// <param name="RemoteContentEnabled">Whether remote images can be loaded at all.</param>
/// <param name="AdditionalDeniedNetworks">Never reached by the image proxy, besides every non-public range.</param>
public sealed record ContentOptions(
    bool TextOnly, bool RemoteContentEnabled, IReadOnlyList<IPNetwork> AdditionalDeniedNetworks);
