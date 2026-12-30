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
    private readonly List<(string Name, string Address)> _mapped = [];
    private MailcowPlace _place = new(IsHere: false, ServesPages: false, "192.0.2.7");

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public async Task What_it_writes_is_a_complete_installation_for_both_processes()
    {
        // The answers come with what people make of them: a word that is no host name, empty lines, a name with signs of JSON.
        var (code, output) = await RunAsync("Mail", "mail.example.net", "", "Say \"hi\" \\ & more", "", "", "", "", "", "", "", "3f9a1c", " secret ", "key");
        Assert.True(code == 0, output);
        Assert.Contains("\"Mail\" does not fit here.", output, StringComparison.Ordinal);
        Assert.Contains("Redirect URI: https://webmail.example.net/auth/oauth/mailcow/callback", output, StringComparison.Ordinal);
        Assert.Contains("docker compose up --detach --wait", output, StringComparison.Ordinal);
        Assert.Equal([("mail.example.net", "192.0.2.7")], _mapped);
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
        Assert.Equal(69, (await RunAsync("s")).Code);
        _results.Enqueue([new("imap", "mail.example.net:993", "nobody", ProbeFailure.NoConnection)]);
        Assert.Equal(0, (await RunAsync("a", "yes", "id-3")).Code);
        Assert.Contains("\"Hostname\": \"mail.example.com\"", Read("config/cowlook.json"), StringComparison.Ordinal);
        Assert.Equal(before["secrets/server/db.password"], Snapshot()["secrets/server/db.password"]);
    }

    [Fact]
    public async Task Without_anybody_the_answers_come_with_the_environment()
    {
        _place = new(IsHere: true, ServesPages: true, null);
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
        Assert.Equal([("mail.example.net", "172.17.0.1")], _mapped);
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

    /// <summary>Answers for every question but those about secrets.</summary>
    private void Answer()
    {
        foreach (var (name, value) in new[]
        {
            ("MAILCOW_HOST", "mail.example.net"), ("COWLOOK_HOST", "webmail.example.net"), ("MAILCOW_NAME", "Example"), ("MAILCOW_ADDRESS", _place.IsHere ? "" : "192.0.2.7"),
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
        var command = new SetupCommand(new SetupFiles(_root), terminal, _ => Task.FromResult(_place), (name, address) =>
        {
            _mapped.Add((name, $"{address}"));
            return true;
        }, () => Task.FromResult(_results.TryDequeue(out var result) ? result : [Works]), IPAddress.Parse("172.17.0.1"), IPAddress.Parse("172.17.0.9"), image: null);
        _mapped.Clear();
        return (await command.RunToEndAsync(), $"{output}");
    }

    private Dictionary<string, string> Snapshot() => Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories).ToDictionary(path => Path.GetRelativePath(_root, path), File.ReadAllText);

    private string PathOf(string name) => Path.Combine(_root, name);

    private string Read(string name) => File.ReadAllText(PathOf(name));
}
