using System.Net;

namespace Cowlook.Server.Setup;

/// <summary>A network of the operator that cowlook can join.</summary>
/// <param name="Gateways">The host as the containers of this network see it.</param>
/// <param name="HasMailcow">Containers of mailcow are in it.</param>
/// <param name="IsAttached">This container is in it already.</param>
internal sealed record DockerNetwork(string Name, IReadOnlyList<IPNetwork> Subnets, IReadOnlyList<IPAddress> Gateways, bool HasMailcow, bool IsAttached);
