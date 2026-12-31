using System.Net;

namespace Cowlook.Server.Setup;

/// <summary>A container as its neighbours in a network see it.</summary>
/// <param name="Name">What the others best call it: the name of its service in a Compose file, which stays when the container is made anew.</param>
/// <param name="Ports">Those it says it listens on. Not everybody says so.</param>
internal sealed record NetworkContainer(string Name, IPAddress Address, IReadOnlyList<int> Ports);
