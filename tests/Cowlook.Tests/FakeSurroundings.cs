using System.Net;
using Cowlook.Server.Setup;

namespace Cowlook.Tests;

/// <summary>A host with the networks and containers a test needs.</summary>
internal sealed class FakeSurroundings : ISurroundings
{
    public MailcowPlace Place { get; set; } = new(IsHere: false, ServesPages: false, "192.0.2.7");
    public string? MailcowName { get; set; }
    public IReadOnlyList<DockerNetwork> Networks { get; set; } = [];
    public Dictionary<MailcowService, ServicePlace> Found { get; set; } = [];

    /// <summary>The names on the certificates, by host and port.</summary>
    public Dictionary<string, string> Certificates { get; } = [];
    public List<(string Name, string Address)> Mapped { get; } = [];
    public List<string> Joined { get; } = [];

    /// <summary>What Docker says to whoever wants to join a network.</summary>
    public string? Refusal { get; set; }

    public IPAddress? Gateway => IPAddress.Parse("172.17.0.1");
    public IPAddress? Bridge => Gateway;
    public IPAddress? Own => IPAddress.Parse("172.17.0.9");
    public bool SeesDocker { get; set; } = true;
    public string? NetworkWithDockerControl { get; set; }

    public Task<string?> FindMailcowNameAsync() => Task.FromResult(MailcowName);

    public Task<MailcowPlace> LocateAsync(string host) => Task.FromResult(Place);

    public Task<IReadOnlyList<DockerNetwork>> ListNetworksAsync() => Task.FromResult(Networks);

    public Task<(DockerNetwork? Joined, string? Refusal)> JoinAsync(string network)
    {
        Joined.Add(network);
        return Task.FromResult<(DockerNetwork?, string?)>(Refusal is null ? (Networks.FirstOrDefault(other => other.Name == network), null) : (null, Refusal));
    }

    public Task<IReadOnlyDictionary<MailcowService, ServicePlace>> FindServicesAsync(string network, string host) => Task.FromResult<IReadOnlyDictionary<MailcowService, ServicePlace>>(Found);

    public Task<bool> HasDockerControlAsync(string network) => Task.FromResult(network == NetworkWithDockerControl);

    public Task<string?> FindServerNameAsync(ServicePlace place, bool isSieve, IReadOnlyList<string> names) =>
        Task.FromResult(Certificates.TryGetValue($"{place}", out var name) && names.Contains(name) ? name : null);

    public Task<(string Front, string Broker)> FindFreeSubnetsAsync() => Task.FromResult(("172.30.0.0/24", "172.30.1.0/24"));

    public bool Map(string name, IPAddress address)
    {
        Mapped.Add((name, $"{address}"));
        return true;
    }
}
