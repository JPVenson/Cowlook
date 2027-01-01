using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;

namespace Cowlook.Server.Setup;

/// <summary>The real ones: Docker itself if the operator has given its socket, otherwise what can be seen from inside of this container.</summary>
internal sealed partial class Surroundings : ISurroundings, IDisposable
{
    private const string Mounts = "/proc/self/mountinfo", DockerControl = "dockerapi-mailcow";
    private static readonly TimeSpan JoinPatience = TimeSpan.FromSeconds(5);

    private readonly DockerEngine? _engine;

    private Surroundings(DockerEngine? engine, IPAddress? bridge) => (_engine, Bridge) = (engine, bridge);

    /// <remarks>Read now, because the way out of this container can be another one after it has joined a network.</remarks>
    public IPAddress? Gateway { get; } = HostNetwork.Gateway;
    public IPAddress? Own { get; } = HostNetwork.Own;
    public IPAddress? Bridge { get; }
    public bool SeesDocker => _engine is not null;

    public static async Task<Surroundings> LookAroundAsync()
    {
        var engine = File.Exists(DockerEngine.Socket) ? new DockerEngine(DockerEngine.Socket) : null;
        if (engine is not null && !await engine.AnswersAsync())
        {
            engine.Dispose();
            engine = null;
        }

        // In a network of its own the gateway of this container is that of the network, which can go.
        return new(engine, engine is not null ? await engine.FindBridgeAsync() ?? HostNetwork.Gateway : (await NeighbourScan.ListNetworksAsync()).Count == 0 ? HostNetwork.Gateway : null);
    }

    public void Dispose() => _engine?.Dispose();

    public async Task<string?> FindMailcowNameAsync() => _engine is null ? null : await _engine.FindMailcowNameAsync();

    public Task<MailcowPlace> LocateAsync(string host) => MailcowFinder.LocateAsync(host, Gateway);

    public async Task<IReadOnlyList<DockerNetwork>> ListNetworksAsync()
    {
        var attached = await NeighbourScan.ListNetworksAsync();
        return _engine is null ? attached : [.. (await _engine.ListNetworksAsync()).Select(network => network with { IsAttached = attached.Any(own => own.Name == network.Name) })];
    }

    public async Task<(DockerNetwork? Joined, string? Refusal)> JoinAsync(string network)
    {
        var known = (await ListNetworksAsync()).FirstOrDefault(other => other.Name == network);
        if (known is null or { IsAttached: true } || _engine is null)
        {
            return (known, null);
        }

        if (await _engine.FindContainerAsync(FindOwnNames()) is not { } own)
        {
            return (null, "it does not know this container, so the socket may belong to another Docker");
        }

        if (await _engine.JoinAsync(network, own) is { } refusal)
        {
            return (null, refusal);
        }

        // The card appears a moment after the answer.
        for (var start = DateTime.UtcNow; DateTime.UtcNow - start < JoinPatience; await Task.Delay(100))
        {
            if ((await NeighbourScan.ListNetworksAsync()).Any(own => own.Name == network))
            {
                break;
            }
        }

        return (known with { IsAttached = true }, null);
    }

    public async Task<IReadOnlyDictionary<MailcowService, ServicePlace>> FindServicesAsync(string network, string host)
    {
        if (_engine is not null)
        {
            return await MailcowFinder.FindAsync(await _engine.ListContainersAsync(network), host);
        }

        return (await NeighbourScan.ListNetworksAsync()).FirstOrDefault(own => own.Name == network) is { } attached ? await MailcowFinder.FindAsync(await NeighbourScan.ListContainersAsync(attached), host)
            : new Dictionary<MailcowService, ServicePlace>();
    }

    public async Task<bool> HasDockerControlAsync(string network)
    {
        try
        {
            return (await Dns.GetHostAddressesAsync($"{DockerControl}.{network}")).Length != 0;
        }
        catch (SocketException)
        {
            return false;
        }
    }

    public async Task<string?> FindServerNameAsync(ServicePlace place, bool isSieve, IReadOnlyList<string> names) => (await ShownCertificate.ReadAsync(place.Host, place.Port, names, isSieve))?.Name;

    public async Task<(string Front, string Broker)> FindFreeSubnetsAsync()
    {
        var used = _engine is null ? [] : await _engine.ListSubnetsAsync();
        for (var third = 0; third < 254; third += 2)
        {
            var (front, broker) = (IPNetwork.Parse($"172.30.{third}.0/24"), IPNetwork.Parse($"172.30.{third + 1}.0/24"));
            if (!used.Any(other => Overlaps(front, other) || Overlaps(broker, other)))
            {
                return ($"{front}", $"{broker}");
            }
        }

        throw new SetupStoppedException("There is no free network below 172.30.0.0/16. Name two with COWLOOK_SUBNET and BROKER_SUBNET.", Configuration.ExitCodes.Usage);
    }

    public bool Map(string name, IPAddress address) => HostNetwork.Map(name, address);

    private static bool Overlaps(IPNetwork one, IPNetwork other) => one.BaseAddress.AddressFamily == other.BaseAddress.AddressFamily && (one.Contains(other.BaseAddress) || other.Contains(one.BaseAddress));

    /// <summary>Docker binds files into every container that lie in a directory with its id. Its host name is the beginning of it, unless somebody has given it another one.</summary>
    private static IEnumerable<string> FindOwnNames() =>
        (File.Exists(Mounts) ? ContainerDirectory().Matches(File.ReadAllText(Mounts)).Select(match => match.Groups[1].Value) : []).Append(Environment.MachineName).Distinct();

    [GeneratedRegex("/containers/([0-9a-f]{64})/")]
    private static partial Regex ContainerDirectory();
}
