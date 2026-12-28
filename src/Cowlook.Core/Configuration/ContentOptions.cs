using System.Net;

namespace Cowlook.Core.Configuration;

/// <summary>What may be shown, and what may be fetched from elsewhere.</summary>
/// <param name="TextOnly">Shows every message as text.</param>
/// <param name="RemoteContentEnabled">Whether remote images can be loaded at all.</param>
/// <param name="AdditionalDeniedNetworks">Never reached at the wish of a sender or a user, besides every non-public range.</param>
/// <param name="AllowedCalendarNetworks">Networks that are not public and may hold calendars people add, for example of a server in the same company.</param>
public sealed record ContentOptions(
    bool TextOnly, bool RemoteContentEnabled, IReadOnlyList<IPNetwork> AdditionalDeniedNetworks, IReadOnlyList<IPNetwork> AllowedCalendarNetworks);
