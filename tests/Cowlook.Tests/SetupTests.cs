using System.Net;
using System.Runtime.Versioning;
using System.Text;
using Cowlook.Core.Mail;
using Cowlook.Server.Configuration;
using Cowlook.Server.Setup;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace Cowlook.Tests;

/// <summary>The verb <c>setup</c>: what it asks, what it writes, and that it does not end before everything works.</summary>
[UnsupportedOSPlatform("windows")]
public sealed class SetupTests : IDisposable
{
    private static readonly string[] Shipped = ["compose.yaml", "init/10-cowlook.sql", "bin/cowlook-backup", "bin/cowlook-restore"];
    private static readonly ServiceProbe Works = new("imap", "mail.example.net:993");
    private readonly string _root = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, $"setup-{Guid.NewGuid():N}")).FullName;
    private readonly Dictionary<string, string> _variables = [];
    private readonly Queue<IReadOnlyList<ServiceProbe>?> _results = [];
    private readonly FakeSurroundings _surroundings = new();

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public async Task What_it_writes_is_a_complete_installation_for_both_processes()
    {
        // The answers come with what people make of them: a word that is no host name, empty lines, a name with signs of JSON.
        var (code, output) = await RunAsync("Mail", "mail.example.net", "", "Say \"hi\" \\ & more", "", "", "", "", "", "", "", "", "", "3f9a1c", " secret ", "key");
        Assert.True(code == 0, output);
        Assert.Contains("\"Mail\" does not fit here.", output, StringComparison.Ordinal);
        Assert.Contains("Redirect URI: https://webmail.example.net/auth/oauth/mailcow/callback", output, StringComparison.Ordinal);
        Assert.Contains("docker compose up --detach --wait", output, StringComparison.Ordinal);
        Assert.Equal([("mail.example.net", "192.0.2.7")], _surroundings.Mapped);
        Assert.Equal(("secret", "key"), (Read("secrets/broker/mailcow-oauth.secret"), Read("secrets/broker/mailcow-api.key")));
        Assert.Equal((64, Read("secrets/server/broker.token")), (Read("secrets/server/db.password").Length, Read("secrets/broker/broker.token")));
        Assert.Contains("COWLOOK_IMAGE=cowlook\n", Read(".env"), StringComparison.Ordinal);
        Assert.Contains("MAILCOW_HOST=mail.example.net\nMAILCOW_ADDRESS=192.0.2.7\n", Read(".env"), StringComparison.Ordinal);
        Assert.Contains("proxy_pass http://127.0.0.1:8480;", Read("proxy/cowlook.conf"), StringComparison.Ordinal);
        Assert.DoesNotContain("@", Read("proxy/cowlook.conf") + Read(".env"), StringComparison.Ordinal);
        Assert.All(Shipped, name => Assert.True(Read(name).Length > 100, name));

        // Nobody else on the host may read them, and the check does not stumble over it either.
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead, File.GetUnixFileMode(PathOf("secrets/broker/mailcow-api.key")));
        Assert.Equal(UnixFileMode.None, File.GetUnixFileMode(PathOf("secrets")) & (UnixFileMode.OtherExecute | UnixFileMode.OtherRead));
        foreach (var process in new[] { ConfigurationProcess.Server, ConfigurationProcess.Broker })
        {
            var view = new SetupFiles(_root).CreateView(process);
            var builder = WebApplication.CreateEmptyBuilder(new() { EnvironmentName = Environments.Production });
            using var report = new StringWriter();
            Assert.True(StartupConfiguration.TryLoad(builder.Configuration, builder.Environment, new(true, $"{view.FullName}/config/cowlook.json", view.FullName, process, false, false), report, out var options), $"{report}");
            Assert.Equal(("Say \"hi\" \\ & more", "3f9a1c", true, true, IPNetwork.Parse("172.30.0.1/32")),
                (options.BackEnd!.DisplayName, options.BackEnd.Mailcow.ClientId, options.BackEnd.Mailcow.ShowsQuarantine, options.BackEnd.Mailcow.OffersTemporaryAddresses && options.BackEnd.Mailcow.OffersSpamFilter, options.Hosting.TrustedProxies[0]));
            view.Delete(recursive: true);
        }

        // The links of the view are gone, and the files are not.
        Assert.True(File.Exists(PathOf("config/cowlook.json")));
    }

    [Fact]
    public async Task It_goes_on_until_every_connection_works()
    {
        _results.Enqueue([Works, new("mailcow OAuth2", "https://mail.example.net/", "refused", ProbeFailure.ClientRefused)]);
        _results.Enqueue([Works, new("mailcow API", "https://mail.example.net/", "refused", ProbeFailure.KeyRefused)]);
        _results.Enqueue(null);
        _results.Enqueue([Works]);
        Answer();
        var (code, output) = await RunAsync("id-1", "secret-1", "key-1", "c", "id-2", "", "secret-2", "k", "key-2", "");
        Assert.True(code == 0, output);
        Assert.Contains("\"ClientId\": \"id-2\"", Read("config/cowlook.json"), StringComparison.Ordinal);
        Assert.Equal(("secret-2", "key-2"), (Read("secrets/broker/mailcow-oauth.secret"), Read("secrets/broker/mailcow-api.key")));
        Assert.Contains("client ID and client secret have to belong to the same app", output, StringComparison.Ordinal);
        Assert.Empty(_results);

        // Once more it asks nothing and changes nothing but looks again.
        var before = Snapshot();
        (code, output) = await RunAsync();
        Assert.Equal((0, true), (code, output.Contains("The settings are made", StringComparison.Ordinal)));
        Assert.Equal(before, Snapshot());

        // Whoever stops can go on, and whoever has another mailcow is asked everything again.
        _results.Enqueue([new("imap", "mail.example.net:993", "nobody", ProbeFailure.NoConnection)]);
        _variables["MAILCOW_HOST"] = "mail.example.com";
        (code, output) = await RunAsync("s");
        Assert.Equal((69, true), (code, output.Contains("a firewall such as ufw", StringComparison.Ordinal)));
        _results.Enqueue([new("imap", "mail.example.net:993", "nobody", ProbeFailure.NoConnection)]);
        Assert.Equal(0, (await RunAsync("a", "", "", "yes", "id-3")).Code);
        Assert.Contains("\"Hostname\": \"mail.example.com\"", Read("config/cowlook.json"), StringComparison.Ordinal);
        Assert.Equal(before["secrets/server/db.password"], Snapshot()["secrets/server/db.password"]);
    }

    [Fact]
    public async Task Without_anybody_the_answers_come_with_the_environment()
    {
        _surroundings.Place = new(IsHere: true, ServesPages: true, null);
        Answer();
        Directory.CreateDirectory(PathOf("secrets/broker"));
        File.WriteAllText(PathOf("secrets/broker/mailcow-oauth.secret"), "secret");
        File.WriteAllText(PathOf("secrets/broker/mailcow-api.key"), "key");
        _variables["MAILCOW_CLIENT_ID"] = "id";
        _variables["COWLOOK_PROXY"] = "mailcow";
        _variables["COWLOOK_SUBNET"] = "10.9.8.0/24";
        var (code, output) = await RunAsync();
        Assert.True(code == 0, output);
        Assert.DoesNotContain("[", output, StringComparison.Ordinal);

        // mailcow's nginx is in a container and reaches cowlook at the bridge of the host.
        Assert.Contains("COWLOOK_BIND=172.17.0.1\n", Read(".env"), StringComparison.Ordinal);
        Assert.Contains("MAILCOW_ADDRESS=host-gateway\n", Read(".env"), StringComparison.Ordinal);
        Assert.Contains("proxy_pass http://172.17.0.1:8480;", Read("proxy/cowlook.conf"), StringComparison.Ordinal);
        Assert.Contains("\"TrustedProxies\": [ \"10.9.8.1\" ]", Read("config/cowlook.json"), StringComparison.Ordinal);
        Assert.Contains("ADDITIONAL_SAN", output, StringComparison.Ordinal);
        Assert.Equal([("mail.example.net", "172.17.0.1")], _surroundings.Mapped);
    }

    [Theory]
    [InlineData("MAILCOW_HOST", "mail.example.net; rm"), InlineData("COWLOOK_HOST", "mail.example.net"), InlineData("MAILCOW_ADDRESS", "somewhere"), InlineData("COWLOOK_SUBNET", "172.30.1.0/24")]
    [InlineData("COWLOOK_IMAGE", "a b"), InlineData("MAILCOW_NAME", "a\nb"), InlineData("COWLOOK_QUARANTINE", "perhaps")]
    public async Task An_answer_that_does_not_fit_writes_no_settings(string variable, string value)
    {
        Answer();
        _variables[variable] = value;
        Assert.Equal(64, (await RunAsync()).Code);
        Assert.False(File.Exists(PathOf(".env")));
        Assert.False(File.Exists(PathOf("config/cowlook.json")));
    }

    [Fact]
    public async Task Changes_by_hand_stay()
    {
        Answer();
        Assert.Equal(69, (await RunAsync()).Code);
        File.AppendAllText(PathOf("compose.yaml"), "# mine\n");
        File.WriteAllText(PathOf("config/ca.pem"), "certificate");
        File.WriteAllText(PathOf("config/cowlook.json"), """
            { "Cowlook": { "Hosting": { "PublicUrl": "https://webmail.example.net/" }, "BackEnds": {
              "outlook": { "Type": "outlook", "OAuth2": { "ClientId": "of-microsoft" } },
              "post": {
                "OAuth2": { "ClientId": "old" },
                "Type": "mailcow" } } } }
            """);
        File.Delete(PathOf("secrets/broker/mailcow-oauth.secret"));
        _results.Enqueue([new("mailcow OAuth2", "", "refused", ProbeFailure.ClientRefused)]);
        var (code, output) = await RunAsync("secret", "key", "c", "new", "secret");
        Assert.True(code == 0, output);
        Assert.Contains("https://webmail.example.net/auth/oauth/post/callback", output, StringComparison.Ordinal);
        Assert.EndsWith("# mine\n", Read("compose.yaml"), StringComparison.Ordinal);
        Assert.DoesNotContain("# mine", Read("compose.yaml.new"), StringComparison.Ordinal);
        var settings = Read("config/cowlook.json");
        Assert.Contains("\"ClientId\": \"of-microsoft\"", settings, StringComparison.Ordinal);
        Assert.Contains("\"ClientId\": \"new\"", settings, StringComparison.Ordinal);
        Assert.Contains("\"Tls\": { \"TrustAnchorFile\": \"/opt/cowlook/config/ca.pem\" },\n        \"Type\": \"mailcow\"", settings, StringComparison.Ordinal);

        // Only one of the two files: nobody can guess the other one.
        File.Delete(PathOf(".env"));
        (code, output) = await RunAsync();
        Assert.Equal((78, true), (code, output.Contains(".env is not", StringComparison.Ordinal)));
    }

    /// <summary>The containers of mailcow by their names, and beside cowlook a reverse proxy in another network.</summary>
    [Fact]
    public async Task It_finds_the_containers_of_mailcow_in_their_network_and_joins_it()
    {
        _surroundings.MailcowName = "mail.example.net";
        _surroundings.NetworkWithDockerControl = "mailcow_net";
        _surroundings.Networks = [Network("mailcow_net", "172.22.1.0/24", "172.22.1.1", hasMailcow: true), Network("web", "172.18.0.0/16", "172.18.0.1")];
        _surroundings.Found = new()
        {
            [MailcowService.Web] = new("nginx-mailcow", 8443), [MailcowService.Dav] = new("nginx-mailcow", 8443), [MailcowService.Imap] = new("dovecot-mailcow", 993),
            [MailcowService.Smtp] = new("postfix-mailcow", 465), [MailcowService.Sieve] = new("dovecot-mailcow", 4190)
        };
        var (code, output) = await RunAsync("", "", "", "mailcow_net", "", "container", "web", "", "no", "no", "no", "no", "", "id", "secret", "key");
        Assert.True(code == 0, output);
        Assert.Contains("mailcow_net  172.22.1.0/24  with mailcow's containers", output, StringComparison.Ordinal);
        Assert.Contains("dovecot-mailcow:993", output, StringComparison.Ordinal);
        Assert.Contains("Note: in mailcow_net mailcow's \"dockerapi\"", output, StringComparison.Ordinal);
        Assert.Contains("Allow API access from: 172.22.1.0/24, which is the network mailcow_net", output, StringComparison.Ordinal);
        Assert.Contains("http://cowlook:8080, in the network web", output, StringComparison.Ordinal);
        Assert.Contains("--force-recreate", output, StringComparison.Ordinal);
        Assert.Equal(["mailcow_net"], _surroundings.Joined.Distinct());
        Assert.Contains("MAILCOW_NETWORK=mailcow_net\nPROXY_NETWORK=web\n", Read(".env"), StringComparison.Ordinal);
        Assert.Contains("proxy_pass http://cowlook:8080;", Read("proxy/cowlook.conf"), StringComparison.Ordinal);
        Assert.Equal("""
            services:
              cowlook:
                networks:
                  mailcow:
                  proxy:
              cowlook-broker:
                networks:
                  mailcow:
            networks:
              mailcow:
                name: "${MAILCOW_NETWORK:?see .env}"
                external: true
              proxy:
                name: "${PROXY_NETWORK:?see .env}"
                external: true

            """, Read("compose.override.yaml")[(Read("compose.override.yaml").IndexOf('\n', StringComparison.Ordinal) + 1)..]);

        var backEnd = Load(out var hosting).BackEnd!;
        Assert.Equal(("https://mail.example.net/", "nginx-mailcow", 8443), (backEnd.WebUrl.AbsoluteUri, backEnd.Web!.Host, backEnd.Web.Port));
        Assert.Equal(backEnd.Web, backEnd.Dav!.Endpoint);
        Assert.Equal(("dovecot-mailcow", 993, "postfix-mailcow", 465, "dovecot-mailcow", 4190),
            (backEnd.Imap.Endpoint.Host, backEnd.Imap.Endpoint.Port, backEnd.Smtp.Host, backEnd.Smtp.Port, backEnd.Filters.Endpoint!.Host, backEnd.Filters.Endpoint.Port));

        // Requests can come from the gateway of any of its networks, and from the proxy.
        Assert.Equal(["172.30.0.1/32", "172.22.1.1/32", "172.18.0.1/32", "172.18.0.0/16"], hosting.TrustedProxies.Select(proxy => $"{proxy}"));

        // Once more it only joins and looks. Without the network in .env the file for Compose goes, and one of the operator stays.
        var before = Snapshot();
        Assert.Equal(0, (await RunAsync()).Code);
        Assert.Equal(before, Snapshot());
        File.WriteAllText(PathOf("compose.override.yaml"), "services: {}\n");
        (code, output) = await RunAsync();
        Assert.Equal((0, true, "services: {}\n"), (code, output.Contains("your compose.override.yaml stays", StringComparison.Ordinal), Read("compose.override.yaml")));
        Assert.Contains("MAILCOW_NETWORK", Read("compose.networks.yaml"), StringComparison.Ordinal);
        File.Move(PathOf("compose.networks.yaml"), PathOf("compose.override.yaml"), overwrite: true);
        File.WriteAllText(PathOf(".env"), Read(".env").Replace("=mailcow_net", "=", StringComparison.Ordinal).Replace("=web", "=", StringComparison.Ordinal));
        Assert.Equal(0, (await RunAsync()).Code);
        Assert.False(File.Exists(PathOf("compose.override.yaml")));
    }

    /// <summary>A proxy in a container has the port 443, and a firewall keeps containers away from the host, so mailcow does not seem to be here.</summary>
    [Fact]
    public async Task What_it_proposes_leads_around_a_firewall_and_to_the_proxy()
    {
        _surroundings.MailcowName = "mail.example.net";
        _surroundings.Networks = [Network("mailcow_net", "172.22.1.0/24", "172.22.1.1", hasMailcow: true), Network("proxy_net", "172.18.0.0/16", "172.18.0.1") with { HasProxy = true }];
        _surroundings.Found = new() { [MailcowService.Web] = new("nginx-mailcow", 443), [MailcowService.Imap] = new("dovecot-mailcow", 993), [MailcowService.Smtp] = new("postfix-mailcow", 465), [MailcowService.Sieve] = new("dovecot-mailcow", 4190) };
        var (code, output) = await RunAsync("", "", "", "", "", "", "", "", "no", "no", "no", "no", "", "id", "secret", "key");
        Assert.True(code == 0, output);
        Assert.Contains("proxy_net  172.18.0.0/16  with your reverse proxy", output, StringComparison.Ordinal);
        Assert.Contains("MAILCOW_NETWORK=mailcow_net\nPROXY_NETWORK=proxy_net\n", Read(".env"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Cowlook_can_have_several_names()
    {
        _surroundings.Place = new(IsHere: true, ServesPages: true, "192.0.2.7");
        Answer();
        _variables["COWLOOK_HOST"] = "webmail.example.net, post.example.com mail.example.com";
        _variables["COWLOOK_PROXY"] = "mailcow";
        var (code, output) = await RunAsync("id", "secret", "key");
        Assert.True(code == 0, output);
        Load(out var hosting);
        Assert.Equal(["https://webmail.example.net/", "https://post.example.com/", "https://mail.example.com/"], hosting.Urls.Select(url => url.AbsoluteUri));
        Assert.Contains("    server_name webmail.example.net post.example.com mail.example.com;", Read("proxy/cowlook.conf"), StringComparison.Ordinal);
        Assert.Contains("Redirect URI: https://webmail.example.net/auth/oauth/mailcow/callback", output, StringComparison.Ordinal);
        Assert.Contains("Add webmail.example.net,post.example.com,mail.example.com to ADDITIONAL_SAN", output, StringComparison.Ordinal);

        _variables["COWLOOK_HOST"] = "webmail.example.net,nonsense";
        File.Delete(PathOf(".env"));
        File.Delete(PathOf("config/cowlook.json"));
        Assert.Equal(64, (await RunAsync()).Code);
    }

    [Fact]
    public async Task If_Docker_refuses_it_says_why_and_how_it_goes_without()
    {
        _surroundings.Networks = [Network("mailcow_net", "172.22.1.0/24", "172.22.1.1", hasMailcow: true)];
        _surroundings.Refusal = "failed to add interface veth1 to sandbox.";
        var (code, output) = await RunAsync("mail.example.net", "", "", "mailcow_net");
        Assert.Equal(64, code);
        Assert.Contains("join the network \"mailcow_net\": failed to add interface veth1 to sandbox. Start it in that network:", output, StringComparison.Ordinal);
        Assert.Contains("--network mailcow_net --volume /opt/cowlook:", output, StringComparison.Ordinal);
        Assert.Contains("--volume /var/run/docker.sock:/var/run/docker.sock cowlook setup", output, StringComparison.Ordinal);
        Assert.False(File.Exists(PathOf(".env")));
    }

    [Fact]
    public async Task Every_service_can_have_a_name_and_a_port_of_its_own()
    {
        _surroundings.Certificates["imap.example.net:1993"] = "imap.example.net";
        _surroundings.Certificates["smtp.example.net:465"] = "mail.example.net";
        var (code, output) = await RunAsync("mail.example.net", "", "", "no", "https://admin.example.net:8443", "", "dav.example.net", "imap.example.net:1993", "smtp.example.net", "bad name:1", "filters_1:4191",
            "", "no", "no", "no", "no", "", "", "id", "secret", "key");
        Assert.True(code == 0, output);
        Assert.Contains("\"bad name:1\" does not fit here.", output, StringComparison.Ordinal);
        Assert.Contains("https://admin.example.net:8443/admin", output, StringComparison.Ordinal);

        // Nothing goes by the name of mailcow any more, so nobody is asked for its address.
        Assert.DoesNotContain("Address of mailcow,", output, StringComparison.Ordinal);
        var backEnd = Load(out _).BackEnd!;
        Assert.Equal(("https://admin.example.net:8443/", null, "https://admin.example.net:8443/SOGo/dav/", "dav.example.net", 8443),
            (backEnd.WebUrl.AbsoluteUri, backEnd.Web, backEnd.Dav!.BaseUrl.AbsoluteUri, backEnd.Dav.Endpoint!.Host, backEnd.Dav.Endpoint.Port));
        Assert.Equal(("imap.example.net", 1993, "imap.example.net"), (backEnd.Imap.Endpoint.Host, backEnd.Imap.Endpoint.Port, backEnd.Imap.Endpoint.ServerName));

        // Its certificate is the one of mailcow, which is what cowlook expects anyway.
        Assert.Equal(("smtp.example.net", 465, null), (backEnd.Smtp.Host, backEnd.Smtp.Port, backEnd.Smtp.ServerName));
        Assert.Equal(("filters_1", 4191), (backEnd.Filters.Endpoint!.Host, backEnd.Filters.Endpoint.Port));
        Assert.False(File.Exists(PathOf("compose.override.yaml")));
    }

    [Fact]
    public async Task Networks_and_services_can_come_with_the_environment()
    {
        Answer();
        _variables["MAILCOW_NETWORK"] = "mailcow_net";
        _variables["MAILCOW_IMAP"] = "mail-in:10993";
        _variables["COWLOOK_PROXY"] = "container";
        _variables["PROXY_NETWORK"] = "elsewhere";
        _variables["PROXY_SUBNET"] = "10.5.0.0/16";
        _surroundings.SeesDocker = false;

        // Nobody can try names of a network this container is not in. It says how to start it there, and writes nothing.
        var (code, output) = await RunAsync();
        Assert.Equal((64, true), (code, output.Contains("--network mailcow_net", StringComparison.Ordinal)));
        Assert.False(File.Exists(PathOf(".env")));

        _surroundings.Networks = [Network("mailcow_net", "172.22.1.0/24", "172.22.1.1", hasMailcow: true, isAttached: true)];
        _surroundings.Found = new() { [MailcowService.Imap] = new("dovecot-mailcow", 993), [MailcowService.Sieve] = new("dovecot-mailcow", 4190) };
        (code, output) = await RunAsync();
        Assert.True(code == 69, output); // the secrets are missing
        var backEnd = Load(out var hosting, withSecrets: false).BackEnd!;
        Assert.Equal(("mail-in", 10993, "mail.example.net", "dovecot-mailcow"), (backEnd.Imap.Endpoint.Host, backEnd.Imap.Endpoint.Port, backEnd.Smtp.Host, backEnd.Filters.Endpoint!.Host));
        Assert.Contains("MAILCOW_ADDRESS=192.0.2.7\n", Read(".env"), StringComparison.Ordinal);
        Assert.Contains("10.5.0.0/16", string.Join(' ', hosting.TrustedProxies), StringComparison.Ordinal);
        Assert.Contains("PROXY_NETWORK=elsewhere\n", Read(".env"), StringComparison.Ordinal);
    }

    private static DockerNetwork Network(string name, string subnet, string gateway, bool hasMailcow = false, bool isAttached = false) =>
        new(name, [IPNetwork.Parse(subnet)], [IPAddress.Parse(gateway)], hasMailcow, isAttached);

    /// <summary>The settings as the server reads them.</summary>
    private Core.Configuration.CowlookOptions Load(out Core.Configuration.HostingOptions hosting, bool withSecrets = true)
    {
        if (!withSecrets)
        {
            File.WriteAllText(PathOf("secrets/broker/mailcow-oauth.secret"), "secret");
            File.WriteAllText(PathOf("secrets/broker/mailcow-api.key"), "key");
            File.WriteAllText(PathOf("config/cowlook.json"), Read("config/cowlook.json").Replace("the-client-id-of-mailcow", "id", StringComparison.Ordinal));
        }

        var view = new SetupFiles(_root).CreateView(ConfigurationProcess.Server);
        var builder = WebApplication.CreateEmptyBuilder(new() { EnvironmentName = Environments.Production });
        using var report = new StringWriter();
        Assert.True(StartupConfiguration.TryLoad(builder.Configuration, builder.Environment, new(true, $"{view.FullName}/config/cowlook.json", view.FullName, ConfigurationProcess.Server, false, false), report, out var options), $"{report}");
        view.Delete(recursive: true);
        hosting = options.Hosting;
        return options;
    }

    /// <summary>Answers for every question but those about secrets.</summary>
    private void Answer()
    {
        foreach (var (name, value) in new[]
        {
            ("MAILCOW_HOST", "mail.example.net"), ("COWLOOK_HOST", "webmail.example.net"), ("MAILCOW_NAME", "Example"), ("MAILCOW_ADDRESS", _surroundings.Place.IsHere ? "" : "192.0.2.7"),
            ("COWLOOK_IMAGE", "registry.example/cowlook:1.0"), ("COWLOOK_CHECK_VERSION", "no"), ("COWLOOK_QUARANTINE", "no"), ("COWLOOK_TEMPORARY_ADDRESSES", "no"), ("COWLOOK_SPAM_FILTER", "no")
        })
        {
            _variables[name] = value;
        }
    }

    private async Task<(int Code, string Output)> RunAsync(params string[] answers)
    {
        using var input = new MemoryStream(Encoding.UTF8.GetBytes(string.Concat(answers.Select(answer => $"{answer}\n"))));
        using var output = new StringWriter();
        var terminal = new SetupTerminal(input, output, isTyped: false, _variables.GetValueOrDefault);
        var command = new SetupCommand(new SetupFiles(_root), terminal, _surroundings, () => Task.FromResult(_results.TryDequeue(out var result) ? result : [Works]), image: null);
        _surroundings.Mapped.Clear();
        return (await command.RunToEndAsync(), $"{output}");
    }

    private Dictionary<string, string> Snapshot() => Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories).ToDictionary(path => Path.GetRelativePath(_root, path), File.ReadAllText);

    private string PathOf(string name) => Path.Combine(_root, name);

    private string Read(string name) => File.ReadAllText(PathOf(name));
}
