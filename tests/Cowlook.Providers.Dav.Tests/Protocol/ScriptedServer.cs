using System.Collections.Concurrent;
using System.Text;
using Cowlook.Core.Providers;
using Cowlook.Providers.Dav.Protocol;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Cowlook.Providers.Dav.Tests.Protocol;

/// <summary>A server on a real socket that answers what the test tells it to.</summary>
internal sealed class ScriptedServer : IAsyncDisposable
{
    private readonly WebApplication _application;
    private readonly List<DavClient> _clients = [];

    private ScriptedServer(WebApplication application) => _application = application;

    /// <summary>Answers a request. The default is 404.</summary>
    public Func<HttpContext, string, Task> Handler { get; set; } = (context, _) =>
    {
        context.Response.StatusCode = 404;
        return Task.CompletedTask;
    };

    public ConcurrentQueue<Request> Requests { get; } = new();

    public Uri BaseUrl => new(_application.Urls.Single() + "/dav/");

    public TestCredentials Credentials { get; } = new("me@example.org", "s3cret");

    public static async Task<ScriptedServer> StartAsync()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        var application = builder.Build();
        var server = new ScriptedServer(application);
        application.Run(async context =>
        {
            using var reader = new StreamReader(context.Request.Body);
            var body = await reader.ReadToEndAsync();
            string? Header(string name) => context.Request.Headers.TryGetValue(name, out var value) ? value.ToString() : null;
            server.Requests.Enqueue(new(context.Request.Method, context.Request.Path.Value!, body, Header("Authorization"), Header("Depth"),
                Header("If-Match"), Header("If-None-Match"), Header("User-Agent")));
            await server.Handler(context, body);
        });
        await application.StartAsync();
        return server;
    }

    public IGroupwareProviders Open(DavDialect dialect, Func<DavOptions, DavOptions>? change = null)
    {
        var options = new DavOptions { BaseUrl = BaseUrl, Dialect = dialect, Timeout = TimeSpan.FromSeconds(5) };
        options = (change is null ? options : change(options)).Validate();
        var client = new DavClient(options, NullLogger<DavClient>.Instance);
        _clients.Add(client);
        return new GroupwareProviderFactory(client, options, Samples.Parser).Open(new("me@example.org", Credentials));
    }

    public async ValueTask DisposeAsync()
    {
        _clients.ForEach(client => client.Dispose());
        await _application.DisposeAsync();
    }

    public static Task Reply(HttpContext context, int status, string body = "", params (string Name, string Value)[] headers)
    {
        context.Response.StatusCode = status;
        foreach (var (name, value) in headers)
        {
            context.Response.Headers[name] = value;
        }

        return context.Response.Body.WriteAsync(Encoding.UTF8.GetBytes(body)).AsTask();
    }

    /// <summary>A multistatus answer. Each response is the inner XML of one <c>d:response</c>.</summary>
    public static Task ReplyMultistatus(HttpContext context, params string[] responses) => Reply(context, 207,
        "<?xml version=\"1.0\"?><d:multistatus xmlns:d=\"DAV:\" xmlns:c=\"urn:ietf:params:xml:ns:caldav\" xmlns:card=\"urn:ietf:params:xml:ns:carddav\" "
        + "xmlns:cs=\"http://calendarserver.org/ns/\" xmlns:a=\"http://apple.com/ns/ical/\">" + string.Concat(responses) + "</d:multistatus>");

    public static string Resource(string href, string properties) =>
        $"<d:response><d:href>{href}</d:href><d:propstat><d:prop>{properties}</d:prop><d:status>HTTP/1.1 200 OK</d:status></d:propstat></d:response>";

    public static string Missing(string href) =>
        $"<d:response><d:href>{href}</d:href><d:status>HTTP/1.1 404 Not Found</d:status></d:response>";

    internal sealed record Request(
        string Method, string Path, string Body, string? Authorization, string? Depth, string? IfMatch, string? IfNoneMatch, string? UserAgent);
}
