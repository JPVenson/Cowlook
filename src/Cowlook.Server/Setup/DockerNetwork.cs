using System.Net;

namespace Cowlook.Server.Setup;

/// <summary>A network of the operator that cowlook can join.</summary>
/// <param name="Gateways">The host as the containers of this network see it.</param>
/// <param name="HasMailcow">mailcow's mail server is in it. Its web server alone is often in the network of a reverse proxy, too.</param>
/// <param name="IsAttached">This container is in it already.</param>
internal sealed record DockerNetwork(string Name, IReadOnlyList<IPNetwork> Subnets, IReadOnlyList<IPAddress> Gateways, bool HasMailcow, bool IsAttached)
{
    /// <summary>A container that takes the host's port 443 is in it, and it is none of mailcow's.</summary>
    public bool HasProxy { get; init; }
}
