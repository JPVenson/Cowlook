using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cowlook.Persistence;
using Cowlook.Server.Management;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Cowlook.Integration.Tests;

/// <summary>The commands of architecture/12, section 7.2, as processes that talk to a process.</summary>
public sealed class OperatorCommandTests(CowlookServer server)
{
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_operator_sees_what_works_who_is_there_and_can_put_an_end_to_it()
    {
        var database = await server.CreateDatabaseAsync();
        var root = server.DirectoryOf(database);
        TestUser user, other;
        await using (var before = server.StartAnother(database))
        {
            user = await TestUser.SignInAsync(before, MailServer.Letter("One"), MailServer.Letter("Two"));
            other = await TestUser.SignInAsync(before);

            // Somebody gives the back end another id and is told what that means.
            await using var scope = before.Services.CreateAsyncScope();
            var startup = scope.ServiceProvider.GetRequiredService<IDatabaseStartup>();
            Assert.Equal([("mailcow", 2)], await startup.ListOtherBackEndsAsync(["mail"], _token));
            Assert.Empty(await startup.ListOtherBackEndsAsync(["mail", "mailcow"], _token));
        }

        using var cowlook = new OperatorProcess(server, database, root);
        var (checkCode, connections) = await cowlook.RunAsync("check-config", "--probe");
        Assert.True(checkCode == 0, connections);
        Assert.Matches(@"ok +database +PostgreSQL, schema \d+_\w+\n", connections);
        Assert.EndsWith("Result: all 9 work.\n", connections, StringComparison.Ordinal);
        Assert.Equal((69, true), (await cowlook.RunAsync("app-password", "sweep")) is var (sweepCode, answer) ? (sweepCode, answer.Contains("No broker", StringComparison.Ordinal)) : default);
        Assert.Equal((69, true), (await cowlook.RunAsync("status")) is var (code, text) ? (code, text.Contains("No server", StringComparison.Ordinal)) : default);
        Assert.Equal(1, (await cowlook.RunAsync("healthcheck")).ExitCode);
        await cowlook.StartServerAsync();
        Assert.Equal((0, "ready\n"), await cowlook.RunAsync("healthcheck"));

        var (statusCode, status) = await cowlook.RunAsync("status");
        Assert.True(statusCode == 0, status);
        Assert.Matches(@"ok +mail server, imap +localhost:\d+\n", status);
        Assert.Contains("2 people, 2 with access, 2 sessions", status, StringComparison.Ordinal);
        var json = JsonNode.Parse((await cowlook.RunAsync("status", "--json")).Output)!;
        Assert.Equal(("ok", 2), ((string)json["state"]!, (int)json["numbers"]!["people"]!));

        var list = (await cowlook.RunAsync("account", "list")).Output;
        Assert.Matches($@"{user.Address} +\d{{4}}-\S+ \S+ +1 +yes +2 +0 +0\n", list);
        Assert.Contains("6 folders, 2 messages", (await cowlook.RunAsync("diagnose", user.Address)).Output, StringComparison.Ordinal);
        Assert.Equal(67, (await cowlook.RunAsync("diagnose", "nobody@example.test")).ExitCode);

        Assert.Equal((0, "Sessions and access ended for 1 person.\n"), await cowlook.RunAsync("session", "end", user.Address));
        Assert.Equal((0, "Cache removed for 2 people.\n"), await cowlook.RunAsync("account", "purge", "--all"));
        Assert.Equal((0, "Everything removed for 1 person.\n"), await cowlook.RunAsync("account", "purge", other.Address, "--with-user-data"));
        Assert.Equal(67, (await cowlook.RunAsync("account", "purge", other.Address)).ExitCode);
        var people = JsonNode.Parse((await cowlook.RunAsync("account", "list", "--json")).Output)!.AsArray();
        var left = Assert.Single(people)!;
        Assert.Equal((user.Address, 0, false, 0), ((string)left["address"]!, (int)left["sessions"]!, (bool)left["hasAccess"]!, (int)left["messages"]!));

        var (exported, lines) = await cowlook.RunAsync("audit", "export", "--since", "2026-01-01");
        Assert.Equal(0, exported);
        Assert.Equal(["app-password.created", "app-password.released", "data.purged", "principal.removed", "session.signed-in", "sessions.revoked"],
            lines.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => (string)JsonNode.Parse(line)!["name"]!).Distinct().Order(StringComparer.Ordinal));
        Assert.Equal("", (await cowlook.RunAsync("audit", "export", "--since", "2099-01-01")).Output);

        // Only the user of the server may give orders, and the web server does not know any of this.
        var socket = ManagementSocket.PathFor(root);
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, OperatingSystem.IsWindows() ? default : File.GetUnixFileMode(socket));
        using var browser = new HttpClient { BaseAddress = new($"http://localhost:{cowlook.Port}/") };
        Assert.Equal("ok", await browser.GetStringAsync("status", _token));
        foreach (var path in new[] { ManagementRoutes.People, ManagementRoutes.Audit, ManagementRoutes.Live, ManagementRoutes.Ready })
        {
            Assert.Equal((path, HttpStatusCode.NotFound), (path, (await browser.GetAsync(path, _token)).StatusCode));
        }

        Assert.Equal(69, (await cowlook.RunAsync("migrate")).ExitCode); // The server holds the lock.
        Assert.Equal(0, await cowlook.StopServerAsync());
        Assert.False(File.Exists(socket));
    }

    [Fact]
    public async Task In_production_every_line_of_the_log_is_an_object_and_only_the_own_name_is_answered()
    {
        var database = await server.CreateDatabaseAsync();
        using var cowlook = new OperatorProcess(server, database, server.DirectoryOf(database), "Production");
        var (probed, connections) = await cowlook.RunAsync("check-config", "--probe");
        Assert.True(probed == 69, connections);
        Assert.Contains("ok       database       PostgreSQL, empty: the first start fills it\n", connections, StringComparison.Ordinal);
        Assert.Matches(@"W PRB51\d broker +The broker does not answer\.\n", connections);
        Assert.Matches(@"W PRB51\d imap +localhost:\d+: ", connections);

        await cowlook.StartServerAsync();
        using var browser = new HttpClient { BaseAddress = new($"http://127.0.0.1:{cowlook.Port}/") };
        Assert.Equal(HttpStatusCode.BadRequest, (await browser.GetAsync("login", _token)).StatusCode);
        browser.DefaultRequestHeaders.Host = "webmail.example.test";
        using var page = await browser.GetAsync("login", _token);
        Assert.Equal((HttpStatusCode.OK, false), (page.StatusCode, page.Headers.Contains("Server")));

        // There is no broker and no mailcow behind the ports, and the command says so.
        var (code, status) = await cowlook.RunAsync("status");
        Assert.Equal((1, true), (code, status.Contains("failed    broker", StringComparison.Ordinal)));
        Assert.Contains("failed    mail server, imap", status, StringComparison.Ordinal);
        Assert.Equal(0, await cowlook.StopServerAsync());

        // Before the first line of the log stands the report about the configuration.
        var lines = cowlook.Log.Split('\n', StringSplitOptions.RemoveEmptyEntries).SkipWhile(line => line[0] != '{').ToArray();
        Assert.NotEmpty(lines);
        var entries = lines.Select(line => JsonElement.Parse(line)).ToArray();
        Assert.All(entries, entry =>
        {
            Assert.Matches(@"^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d\.\d{3}Z$", entry.GetProperty("Timestamp").GetString());
            Assert.True(entry.TryGetProperty("Level", out _) && entry.TryGetProperty("Category", out _) && entry.TryGetProperty("Message", out _));
        });
        var loaded = Assert.Single(entries, entry => entry.TryGetProperty("EventName", out var name) && name.GetString() == "ConfigurationLoaded");
        Assert.Equal("https://webmail.example.test/", loaded.GetProperty("Properties").GetProperty("PublicUrl").GetString());
        Assert.Contains(entries, entry => entry.TryGetProperty("EventName", out var name) && name.GetString() == "BrokerUnavailable");
    }
}
