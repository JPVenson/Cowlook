using System.Net;

namespace Cowlook.Server.Setup;

/// <summary>What the set-up can find out about its host, about mailcow and about the networks between the containers.</summary>
internal interface ISurroundings
{
    /// <summary>The host as this container sees it, or null.</summary>
    IPAddress? Gateway { get; }

    /// <summary>The host as the containers of Docker's default bridge see it. It stays when other networks go. Null if this container cannot know it.</summary>
    IPAddress? Bridge { get; }

    /// <summary>The address of this container.</summary>
    IPAddress? Own { get; }

    /// <summary>Whether Docker itself can be asked. Otherwise only the networks this container was started in are known.</summary>
    bool SeesDocker { get; }

    /// <summary>The name mailcow has given itself, or null.</summary>
    Task<string?> FindMailcowNameAsync();

    Task<MailcowPlace> LocateAsync(string host);

    /// <summary>Networks of the operator, those with mailcow first. None of Docker's own.</summary>
    Task<IReadOnlyList<DockerNetwork>> ListNetworksAsync();

    /// <summary>Gets this container into a network, so that the check finds the names in it.</summary>
    /// <returns>Null for the network if that is not possible from here, and what Docker has said if it knows the network.</returns>
    Task<(DockerNetwork? Joined, string? Refusal)> JoinAsync(string network);

    /// <summary>Which containers of a network offer the services of mailcow. This container has to be in it.</summary>
    Task<IReadOnlyDictionary<MailcowService, ServicePlace>> FindServicesAsync(string network, string host);

    /// <summary>Whether mailcow's program that steers Docker is in this network. It answers everybody there and asks for no password.</summary>
    Task<bool> HasDockerControlAsync(string network);

    /// <returns>The first of the names that the certificate there covers, or null.</returns>
    Task<string?> FindServerNameAsync(ServicePlace place, bool isSieve, IReadOnlyList<string> names);

    /// <summary>Two networks nobody uses: between proxy and cowlook, and for the broker.</summary>
    Task<(string Front, string Broker)> FindFreeSubnetsAsync();

    /// <summary>Gives a name an address inside of this container.</summary>
    bool Map(string name, IPAddress address);
}
