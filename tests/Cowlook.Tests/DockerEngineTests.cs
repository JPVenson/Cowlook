using System.Net;
using System.Text.Json;
using Cowlook.Server.Setup;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Cowlook.Tests;

/// <summary>What the set-up reads out of the answers of Docker. They are shortened from those of a real mailcow.</summary>
public sealed class DockerEngineTests : IAsyncLifetime
{
    private const string Dovecot = "3eb4f38d2017aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", Proxy = "77aa38d2017bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
    private const string DovecotListed = $$$"""
        {"Id":"{{{Dovecot}}}","Names":["/mailcowdockerized-dovecot-mailcow-1"],"Labels":{"com.docker.compose.service":"dovecot-mailcow"},
         "NetworkSettings":{"Networks":{"mailcowdockerized_mailcow-network":{},"only-mail":{ } } },
         "Ports":[{"PrivatePort":993,"PublicPort":993,"Type":"tcp"},{"PrivatePort":993,"PublicPort":993,"Type":"tcp"},{"PrivatePort":53,"Type":"udp"}] }
        """;
    private const string SteeringListed = """
        {"Id":"99","Names":["/mailcowdockerized-dockerapi-mailcow-1"],"Labels":{"com.docker.compose.service":"dockerapi-mailcow"},"NetworkSettings":{"Networks":{"mailcowdockerized_mailcow-network":{}}},"Ports":[]}
        """;
    private const string NginxListed = """
        {"Id":"98","Names":["/mailcowdockerized-nginx-mailcow-1"],"Labels":{"com.docker.compose.service":"nginx-mailcow"},"NetworkSettings":{"Networks":{"mailcowdockerized_mailcow-network":{},"apps":{}}},
         "Ports":[{"IP":"127.0.0.1","PrivatePort":8443,"PublicPort":8443,"Type":"tcp"},{"PrivatePort":80,"Type":"tcp"}]}
        """;
    private const string ProxyListed = $$$"""
        {"Id":"{{{Proxy}}}","Names":["/proxy"],"Labels":{},"NetworkSettings":{"Networks":{"apps":{ } } },
         "Ports":[{"IP":"0.0.0.0","PrivatePort":8443,"PublicPort":443,"Type":"tcp"},{"IP":"::","PrivatePort":8443,"PublicPort":443,"Type":"tcp"}] }
        """;
    private readonly string _socket = Path.Combine(Path.GetTempPath(), $"docker-{Guid.NewGuid():N}.sock");
    private readonly List<(string Network, string Container)> _joined = [];
    private WebApplication _docker = null!;
    private DockerEngine _engine = null!;

    public async ValueTask InitializeAsync()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(server => server.ListenUnixSocket(_socket));
        _docker = builder.Build();
        _docker.MapGet("/_ping", () => "OK");
        _docker.MapGet("/networks", () => Json("""
            [{"Name":"bridge","Driver":"bridge","IPAM":{"Config":[{"Subnet":"172.17.0.0/16","Gateway":"172.17.0.1"}]}},
             {"Name":"host","Driver":"host","IPAM":{"Config":null}},{"Name":"none","Driver":"null","IPAM":{"Config":[]}},
             {"Name":"ingress","Driver":"overlay","Ingress":true,"IPAM":{"Config":[{"Subnet":"10.0.0.0/24","Gateway":"10.0.0.1"}]}},
             {"Name":"apps","Driver":"bridge","Ingress":false,"IPAM":{"Config":[{"Subnet":"172.18.0.0/16","Gateway":"172.18.0.1/16"},{"Subnet":"fd00:1::/64"}]}},
             {"Name":"cowlook_front","Driver":"bridge","Labels":{"com.docker.compose.project":"cowlook"},"IPAM":{"Config":[{"Subnet":"172.30.0.0/24"}]}},
             {"Name":"only-mail","Driver":"bridge","IPAM":{"Config":[{"Subnet":"172.19.0.0/16"}]}},
             {"Name":"mailcowdockerized_mailcow-network","Driver":"bridge","IPAM":{"Config":[{"Subnet":"172.22.1.0/24","Gateway":"172.22.1.1"}]}}]
            """));
        _docker.MapGet("/containers/json", (HttpContext context) =>
        {
            var wanted = context.Request.Query["filters"] is [{ } filters] ? JsonElement.Parse(filters) : default;
            var isMail = wanted.ValueKind != JsonValueKind.Object || wanted.GetProperty("network")[0].GetString() == "mailcowdockerized_mailcow-network";
            return Json($"[{(isMail ? $"{DovecotListed},{SteeringListed},{NginxListed}," : "")}{ProxyListed}]");
        });
        _docker.MapGet($"/containers/{Dovecot}/json", () => Json("""
            {"Id":"3eb4f38d2017","Config":{"Env":["TZ=UTC","MAILCOW_HOSTNAME=mail.example.org"]},"NetworkSettings":{"Networks":{"mailcowdockerized_mailcow-network":
             {"Aliases":["mailcowdockerized-dovecot-mailcow-1","dovecot-mailcow","dovecot"],"DNSNames":["mailcowdockerized-dovecot-mailcow-1","dovecot-mailcow","dovecot","3eb4f38d2017"],"IPAddress":"172.22.1.250"}}}}
            """));
        _docker.MapGet($"/containers/{Proxy}/json", () => Json("""
            {"Id":"77aa38d2017bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb","Config":{"Env":null},"NetworkSettings":{"Networks":{"apps":{"Aliases":null,"DNSNames":["77aa38d2017b","proxy"],"IPAddress":"172.18.0.4"}}}}
            """));
        _docker.MapPost("/networks/{name}/connect", async (string name, HttpContext context) =>
        {
            _joined.Add((name, (await JsonDocument.ParseAsync(context.Request.Body)).RootElement.GetProperty("Container").GetString()!));
            return name == "apps" ? Results.Ok() : name == "locked" ? Results.Json(new { message = "failed to add interface veth1 to sandbox" }, statusCode: 500) : Results.StatusCode(403);
        });
        await _docker.StartAsync(TestContext.Current.CancellationToken);
        _engine = new(_socket);
    }

    public async ValueTask DisposeAsync()
    {
        _engine.Dispose();
        await _docker.DisposeAsync();
        File.Delete(_socket);
    }

    [Fact]
    public async Task Only_networks_somebody_can_join_are_named_and_mailcow_comes_first()
    {
        Assert.True(await _engine.AnswersAsync());
        var networks = await _engine.ListNetworksAsync();

        // In the own network of mailcow is also what steers Docker, so another one with its mail server is the better proposal.
        Assert.Equal([("only-mail", true), ("mailcowdockerized_mailcow-network", true), ("apps", false)], networks.Select(network => (network.Name, network.HasMailcow)));

        // Only the web server of mailcow is in the network of the proxy, so nobody finds the mail there.
        Assert.Equal(["apps"], networks.Where(network => network.HasProxy).Select(network => network.Name));
        Assert.Equal(["172.18.0.0/16", "fd00:1::/64"], networks[2].Subnets.Select(subnet => $"{subnet}"));
        Assert.Equal(["172.18.0.1"], networks[2].Gateways.Select(gateway => $"{gateway}"));
        Assert.Equal(IPAddress.Parse("172.17.0.1"), await _engine.FindBridgeAsync());

        // The own networks of Docker take room as well.
        Assert.Contains(IPNetwork.Parse("172.17.0.0/16"), await _engine.ListSubnetsAsync());
        Assert.Equal("mail.example.org", await _engine.FindMailcowNameAsync());
    }

    [Fact]
    public async Task A_container_has_the_name_that_stays()
    {
        var dovecot = (await _engine.ListContainersAsync("mailcowdockerized_mailcow-network"))[0];
        Assert.Equal(("dovecot-mailcow", "172.22.1.250"), (dovecot.Name, $"{dovecot.Address}"));
        Assert.Equal([993], dovecot.Ports);

        // Docker also lists the id of a container among its names. It is another one after every start.
        Assert.Equal("proxy", Assert.Single(await _engine.ListContainersAsync("apps")).Name);
    }

    [Fact]
    public async Task It_joins_with_its_own_container()
    {
        Assert.Equal(Proxy, await _engine.FindContainerAsync(["4711", Proxy]));
        Assert.Null(await _engine.JoinAsync("apps", Proxy));
        Assert.Equal(("apps", Proxy), Assert.Single(_joined));

        // Docker refuses what is so already, and then the container is there.
        Assert.Null(await _engine.JoinAsync("mailcowdockerized_mailcow-network", Dovecot));
        Assert.Equal("failed to add interface veth1 to sandbox", await _engine.JoinAsync("locked", Proxy));
    }

    [Fact]
    public async Task Without_Docker_nothing_is_known()
    {
        using var engine = new DockerEngine($"{_socket}.none");
        Assert.False(await engine.AnswersAsync());
        Assert.Empty(await engine.ListNetworksAsync());
        Assert.Null(await engine.FindMailcowNameAsync());
        Assert.Null(await engine.FindContainerAsync([Proxy]));
        Assert.NotNull(await engine.JoinAsync("apps", Proxy));
    }

    private static IResult Json(string text) => Results.Content(text, "application/json");
}
