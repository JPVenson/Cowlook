using System.Collections.Concurrent;
using System.Net;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Cowlook.Integration.Tests;

/// <summary>A server of somebody else: it answers what a test tells it to and writes down who came.</summary>
internal sealed class WebServer : IAsyncDisposable
{
    private readonly WebApplication _application;

    private WebServer(RequestDelegate answer)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        _application = builder.Build();
        _application.Run(http =>
        {
            Requests.Enqueue((http.Request.Method, http.Request.Path, http.Request.Headers.IfNoneMatch, http.Request.Headers.Authorization));
            return answer(http);
        });
    }

    public ConcurrentQueue<(string Method, string Path, string? KnownVersion, string? Authorization)> Requests { get; } = new();

    public Uri Address => new(_application.Urls.Single());

    public static async Task<WebServer> StartAsync(RequestDelegate answer)
    {
        var server = new WebServer(answer);
        await server._application.StartAsync();
        return server;
    }

    /// <summary>Passes everything on to the calendar server, if the password is right.</summary>
    public static Task<WebServer> StartGuardedCalendarsAsync(Func<string> password)
    {
        var http = new HttpClient(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.Zero, AllowAutoRedirect = false });
        return StartAsync(async context =>
        {
            var credential = Encoding.UTF8.GetString(Convert.FromBase64String(context.Request.Headers.Authorization.ToString()["Basic ".Length..]));
            if (credential[(credential.IndexOf(':', StringComparison.Ordinal) + 1)..] != password())
            {
                context.Response.StatusCode = (int)HttpStatusCode.Unauthorized;
                return;
            }

            using var request = new HttpRequestMessage(new(context.Request.Method), new Uri(DavServer.Current.BaseUrl, context.Request.Path + context.Request.QueryString));
            using var body = new MemoryStream();
            await context.Request.Body.CopyToAsync(body);
            request.Content = new ByteArrayContent(body.ToArray());
            foreach (var (name, value) in context.Request.Headers.Where(header => header.Key is not ("Host" or "Content-Length" or "Transfer-Encoding")))
            {
                _ = request.Headers.TryAddWithoutValidation(name, value.ToString()) || request.Content.Headers.TryAddWithoutValidation(name, value.ToString());
            }

            using var answer = await http.SendAsync(request);
            context.Response.StatusCode = (int)answer.StatusCode;
            foreach (var (name, values) in answer.Headers.Concat(answer.Content.Headers).Where(header => header.Key is not ("Transfer-Encoding" or "Content-Length" or "Connection")))
            {
                context.Response.Headers[name] = values.ToArray();
            }

            await context.Response.Body.WriteAsync(await answer.Content.ReadAsByteArrayAsync());
        });
    }

    public ValueTask DisposeAsync() => _application.DisposeAsync();
}
