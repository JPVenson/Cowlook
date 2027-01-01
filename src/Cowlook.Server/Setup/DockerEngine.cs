using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json;

namespace Cowlook.Server.Setup;

/// <summary>
/// Asks Docker about networks and containers. Only the set-up does this, and only if the operator has given it Docker's socket: whoever has that
/// is root on the host. The one thing it changes is that its own container joins a network.
/// </summary>
internal sealed class DockerEngine(string socket) : IDisposable
{
    public const string Socket = "/var/run/docker.sock";
    private const string ServiceLabel = "com.docker.compose.service", ProjectLabel = "com.docker.compose.project", OwnProject = "cowlook", HostNameVariable = "MAILCOW_HOSTNAME=", DockerControl = "dockerapi-mailcow", MailServer = "dovecot-mailcow";

    /// <summary>A question is answered at once. To join, Docker has to build a network card, and a busy host takes its time.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10), PatienceToJoin = TimeSpan.FromMinutes(1);

    private static readonly string[] MailcowServices = ["nginx-mailcow", MailServer, "postfix-mailcow"];

    private readonly HttpClient _http = new(new SocketsHttpHandler
    {
        UseProxy = false,
        ConnectCallback = async (_, cancellationToken) =>
        {
            var connection = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            try
            {
                await connection.ConnectAsync(new UnixDomainSocketEndPoint(socket), cancellationToken);
                return new NetworkStream(connection, ownsSocket: true);
            }
            catch
            {
                connection.Dispose();
                throw;
            }
        }
    })
    {
        BaseAddress = new("http://docker/"), Timeout = Timeout.InfiniteTimeSpan
    };

    public void Dispose() => _http.Dispose();

    /// <summary>Whether somebody answers. The file alone says little.</summary>
    public async Task<bool> AnswersAsync()
    {
        try
        {
            using var limit = new CancellationTokenSource(Patience);
            using var answer = await _http.GetAsync("_ping", limit.Token);
            return answer.IsSuccessStatusCode;
        }
        catch (Exception exception) when (IsFailure(exception))
        {
            return false;
        }
    }

    /// <summary>The gateway of the default bridge.</summary>
    public async Task<IPAddress?> FindBridgeAsync() => (await ListAllAsync()).FirstOrDefault(network => network.Name == "bridge")?.Gateways.FirstOrDefault(gateway => gateway.AddressFamily == AddressFamily.InterNetwork);

    /// <summary>Those with mailcow come first, and before its own network one in which only some of its containers are. The networks of cowlook are not for joining.</summary>
    public async Task<IReadOnlyList<DockerNetwork>> ListNetworksAsync()
    {
        var steering = FindNetworks((await GetAsync("containers/json")).Where(container => IsService(container, DockerControl)));
        var own = (await GetAsync("networks")).Where(network => Text(Find(network, "Labels") ?? default, ProjectLabel) == OwnProject).Select(network => Text(network, "Name")).ToHashSet();
        return [.. (await ListAllAsync()).Where(network => network.Name != "bridge" && !own.Contains(network.Name)).OrderByDescending(network => network.HasMailcow).ThenBy(network => steering.Contains(network.Name)).ThenBy(network => network.Name, StringComparer.Ordinal)];
    }

    /// <summary>Of every network, also of those that nobody can join.</summary>
    public async Task<IReadOnlyList<IPNetwork>> ListSubnetsAsync() => [.. (await ListAllAsync()).SelectMany(network => network.Subnets)];

    public async Task<IReadOnlyList<NetworkContainer>> ListContainersAsync(string network)
    {
        var found = new List<NetworkContainer>();
        foreach (var container in await GetAsync($"containers/json?filters={Uri.EscapeDataString(JsonSerializer.Serialize(new Dictionary<string, string[]> { ["network"] = [network] }))}"))
        {
            // Only the description of a single container has the names it is known by in the network.
            var id = Text(container, "Id")!;
            if (Find(await GetOneAsync($"containers/{id}/json"), "NetworkSettings", "Networks", network) is { ValueKind: JsonValueKind.Object } place && IPAddress.TryParse(Text(place, "IPAddress"), out var address))
            {
                string[] names = [.. Texts(place, "Aliases"), .. Texts(place, "DNSNames"), .. Texts(container, "Names").Select(name => name.TrimStart('/'))];
                var service = Text(Find(container, "Labels") ?? default, ServiceLabel);
                found.Add(new(service is not null && names.Contains(service) ? service : names.FirstOrDefault(name => !id.StartsWith(name, StringComparison.Ordinal)) ?? $"{address}", address,
                    Find(container, "Ports") is { ValueKind: JsonValueKind.Array } ports
                        ? [.. ports.EnumerateArray().Where(port => Text(port, "Type") == "tcp" && port.TryGetProperty("PrivatePort", out _)).Select(port => port.GetProperty("PrivatePort").GetInt32()).Distinct()] : []));
            }
        }

        return found;
    }

    /// <summary>Every container of mailcow gets the name in its environment.</summary>
    public async Task<string?> FindMailcowNameAsync()
    {
        foreach (var container in (await GetAsync("containers/json")).Where(IsMailcow))
        {
            if (Texts(Find(await GetOneAsync($"containers/{Text(container, "Id")}/json"), "Config") ?? default, "Env").FirstOrDefault(line => line.StartsWith(HostNameVariable, StringComparison.Ordinal)) is { } line)
            {
                return line[HostNameVariable.Length..];
            }
        }

        return null;
    }

    /// <returns>The first of these ids or names that Docker knows, or null.</returns>
    public async Task<string?> FindContainerAsync(IEnumerable<string> names)
    {
        foreach (var name in names)
        {
            if (Text(await GetOneAsync($"containers/{Uri.EscapeDataString(name)}/json"), "Id") is { } id)
            {
                return id;
            }
        }

        return null;
    }

    /// <param name="container">The id of this container.</param>
    /// <returns>What Docker has against it, or null if the container is in the network now.</returns>
    public async Task<string?> JoinAsync(string network, string container)
    {
        string refusal;
        try
        {
            using var limit = new CancellationTokenSource(PatienceToJoin);
            using var body = JsonContent.Create(new Dictionary<string, string> { ["Container"] = container });
            using var answer = await _http.PostAsync($"networks/{Uri.EscapeDataString(network)}/connect", body, limit.Token);
            if (answer.IsSuccessStatusCode)
            {
                return null;
            }

            var text = await answer.Content.ReadAsStringAsync(limit.Token);
            refusal = text.StartsWith('{') && Text(JsonElement.Parse(text), "message") is { } message ? message : $"{(int)answer.StatusCode} {answer.ReasonPhrase}";
        }
        catch (Exception exception) when (IsFailure(exception))
        {
            refusal = exception is OperationCanceledException ? $"no answer within {PatienceToJoin.TotalSeconds:0} seconds" : exception.Message;
        }

        // Docker refuses what is so already, and it can have finished after all.
        return Find(await GetOneAsync($"containers/{container}/json"), "NetworkSettings", "Networks", network) is { ValueKind: JsonValueKind.Object } ? null : refusal;
    }

    private static bool IsFailure(Exception exception) => exception is HttpRequestException or OperationCanceledException or JsonException;

    private static bool IsMailcow(JsonElement container) => IsService(container, MailcowServices);

    private static bool IsService(JsonElement container, params string[] services) => services.Contains(Text(Find(container, "Labels") ?? default, ServiceLabel));

    /// <summary>Whether it has the port 443 of the host, for more than the host itself.</summary>
    private static bool TakesBrowsers(JsonElement container) => Find(container, "Ports") is { ValueKind: JsonValueKind.Array } ports
        && ports.EnumerateArray().Any(port => Find(port, "PublicPort") is { ValueKind: JsonValueKind.Number } number && number.GetInt32() == 443 && Text(port, "Type") == "tcp" && Text(port, "IP")?.StartsWith("127.", StringComparison.Ordinal) != true);

    private static HashSet<string> FindNetworks(IEnumerable<JsonElement> containers) => containers.Select(container => Find(container, "NetworkSettings", "Networks"))
        .SelectMany(networks => networks is { ValueKind: JsonValueKind.Object } known ? known.EnumerateObject().Select(network => network.Name) : []).ToHashSet(StringComparer.Ordinal);

    private async Task<IReadOnlyList<DockerNetwork>> ListAllAsync()
    {
        var containers = await GetAsync("containers/json");
        var (withMailcow, withProxy) = (FindNetworks(containers.Where(container => IsService(container, MailServer))), FindNetworks(containers.Where(container => !IsMailcow(container) && TakesBrowsers(container))));
        var all = new List<DockerNetwork>();
        foreach (var network in await GetAsync("networks"))
        {
            // The network of the host and the one that is none have no addresses, and that of a swarm for its ports is not for containers.
            if (Text(network, "Name") is not { } name || Text(network, "Driver") is "host" or "null" || (network.TryGetProperty("Ingress", out var ingress) && ingress.ValueKind == JsonValueKind.True))
            {
                continue;
            }

            var ranges = Find(network, "IPAM", "Config") is { ValueKind: JsonValueKind.Array } known ? known.EnumerateArray().ToArray() : [];
            all.Add(new(name, [.. ranges.Select(range => IPNetwork.TryParse(Text(range, "Subnet"), out var subnet) ? subnet : (IPNetwork?)null).OfType<IPNetwork>()],
                [.. ranges.Select(range => IPAddress.TryParse(Text(range, "Gateway")?.Split('/')[0], out var gateway) ? gateway : null).OfType<IPAddress>()], withMailcow.Contains(name), IsAttached: false) { HasProxy = withProxy.Contains(name) });
        }

        return all;
    }

    private async Task<IReadOnlyList<JsonElement>> GetAsync(string path) => await GetOneAsync(path) is { ValueKind: JsonValueKind.Array } list ? [.. list.EnumerateArray()] : [];

    /// <returns>Nothing if Docker does not answer. The set-up then asks for what it could have known.</returns>
    private async Task<JsonElement> GetOneAsync(string path)
    {
        try
        {
            using var limit = new CancellationTokenSource(Patience);
            return await _http.GetFromJsonAsync<JsonElement>(path, limit.Token);
        }
        catch (Exception exception) when (IsFailure(exception))
        {
            return default;
        }
    }

    private static JsonElement? Find(JsonElement element, params string[] path)
    {
        foreach (var name in path)
        {
            if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(name, out element))
            {
                return null;
            }
        }

        return element;
    }

    private static string? Text(JsonElement element, string name) => Find(element, name) is { ValueKind: JsonValueKind.String } text && text.GetString() is { Length: > 0 } value ? value : null;

    private static IEnumerable<string> Texts(JsonElement element, string name) => Find(element, name) is { ValueKind: JsonValueKind.Array } list ? list.EnumerateArray().Select(item => item.GetString()).OfType<string>() : [];
}
