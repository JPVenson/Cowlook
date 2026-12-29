using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.RegularExpressions;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;

namespace Cowlook.Integration.Tests;

/// <summary>
/// The Radicale of the development environment, except that every address exists with any password. Each test invents its own people.
/// </summary>
public sealed partial class DavServer : IAsyncDisposable
{
    private const int Port = 5232;
    private const string Image = "cowlook-test-radicale:latest";
    private static readonly Lazy<Task> Built = new(() => BuildAsync(Path.Combine(MailServer.FindRepository(), "deploy", "dev", "radicale")));

    // Radicale closes every connection after its answer without saying so.
    private readonly HttpClient _http = new(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.Zero });
    private IContainer? _container;

    /// <summary>Somebody with one calendar, who is no user of cowlook.</summary>
    public const string Stranger = "stranger@elsewhere.test";

    /// <summary>The one of the own back end. All servers of a run use it.</summary>
    public static DavServer Current { get; private set; } = null!;

    /// <summary>Under the name of this machine, because cowlook sends a password without TLS nowhere else.</summary>
    public Uri BaseUrl => new($"http://127.0.0.1:{_container!.GetMappedPublicPort(Port)}/");

    /// <param name="isOwn">False for the one of another mail server, whose accounts people add to theirs.</param>
    public async Task StartAsync(bool isOwn = true)
    {
        await Built.Value;
        _container = new ContainerBuilder(Image).WithName($"cowlook-integration-dav-{Guid.NewGuid():N}")
            .WithResourceMapping(Encoding.UTF8.GetBytes("""
                [server]
                hosts = 0.0.0.0:5232
                max_connections = 200
                [auth]
                type = none
                [rights]
                type = owner_only
                [storage]
                filesystem_folder = /dev/shm/collections
                """), FilePath.Of("/etc/radicale/config"))
            .WithPortBinding(Port, assignRandomHostPort: true).Build();
        await _container.StartAsync();
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                using var response = await _http.SendAsync(new(HttpMethod.Options, BaseUrl));
                break;
            }
            catch (HttpRequestException) when (attempt < 150)
            {
                await Task.Delay(100);
            }
        }

        if (isOwn)
        {
            Current = this;
            await CalendarSamples.CreateCalendarAsync(Stranger, "elsewhere");
        }
    }

    public async ValueTask DisposeAsync()
    {
        _http.Dispose();
        if (_container is not null)
        {
            await _container.DisposeAsync();
        }
    }

    /// <summary>Whether somebody has ever signed in with this name.</summary>
    public async Task<bool> HasSeenAsync(string user) => (await _container!.ExecAsync(["ls", "/dev/shm/collections/collection-root"])).Stdout.Contains(user, StringComparison.OrdinalIgnoreCase);

    /// <summary>Another program of the same person, such as a phone.</summary>
    /// <param name="path">Below the root of the server.</param>
    public async Task<HttpResponseMessage> SendAsync(string user, string method, string path, string? body = null, string type = "text/calendar; charset=utf-8", string? depth = null)
    {
        using var request = new HttpRequestMessage(new(method), new Uri(BaseUrl, path));
        request.Headers.Authorization = new("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{user}:any")));
        if (depth is not null)
        {
            request.Headers.Add("Depth", depth);
        }

        request.Content = body is null ? null : new StringContent(body.ReplaceLineEndings("\r\n"), MediaTypeHeaderValue.Parse(type));
        return await _http.SendAsync(request);
    }

    public async Task PutAsync(string user, string path, string text, string type = "text/calendar; charset=utf-8")
    {
        using var response = await SendAsync(user, "PUT", path, text, type);
        if (response.StatusCode is not (HttpStatusCode.Created or HttpStatusCode.NoContent or HttpStatusCode.OK))
        {
            throw new InvalidOperationException($"PUT {path}: {response.StatusCode} {await response.Content.ReadAsStringAsync()}");
        }
    }

    /// <returns>Null if there is nothing.</returns>
    public async Task<string?> GetAsync(string user, string path)
    {
        using var response = await SendAsync(user, "GET", path);
        return response.IsSuccessStatusCode ? (await response.Content.ReadAsStringAsync()).ReplaceLineEndings("\n") : null;
    }

    public async Task DeleteAsync(string user, string path)
    {
        using var response = await SendAsync(user, "DELETE", path);
        response.EnsureSuccessStatusCode();
    }

    /// <summary>The paths directly below another one.</summary>
    public async Task<IReadOnlyList<string>> ListAsync(string user, string path)
    {
        using var response = await SendAsync(user, "PROPFIND", path, depth: "1");
        return [.. Href().Matches(await response.Content.ReadAsStringAsync()).Select(match => WebUtility.UrlDecode(match.Groups[1].Value).TrimStart('/')).Where(item => item != path)];
    }

    private static async Task BuildAsync(string directory)
    {
        using var build = Process.Start(new ProcessStartInfo("docker", ["build", "--quiet", "--tag", Image, directory])
        {
            RedirectStandardOutput = true, RedirectStandardError = true
        })!;
        var error = build.StandardError.ReadToEndAsync();
        await build.StandardOutput.ReadToEndAsync();
        await build.WaitForExitAsync();
        if (build.ExitCode != 0)
        {
            throw new InvalidOperationException($"The calendar server's image cannot be built: {await error}");
        }
    }

    [GeneratedRegex("<(?:[A-Za-z]+:)?href>([^<]+)</")]
    private static partial Regex Href();
}
