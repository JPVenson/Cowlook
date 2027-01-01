using System.Net;
using System.Text;
using Cowlook.Core.Providers;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Cowlook.Providers.Dav.Tests;

/// <summary>SOGo gives out its settings only where the operator has added a file to mailcow's web server. Everywhere else it answers with something.</summary>
public sealed class SogoSettingsSourceTests : IAsyncLifetime
{
    private static readonly GroupwareCredential Me = new("me@example.org", "app-password");
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;
    private Func<HttpContext, IResult> _answer = _ => Results.NotFound();
    private WebApplication _web = null!;
    private Uri _address = null!;

    public async ValueTask InitializeAsync()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(server => server.Listen(IPAddress.Loopback, 0));
        _web = builder.Build();
        _web.MapGet("/SOGo/dav/cowlook-settings", context => _answer(context).ExecuteAsync(context));
        await _web.StartAsync(_token);
        _address = new($"{_web.Urls.First()}/SOGo/dav/");
    }

    public ValueTask DisposeAsync() => _web.DisposeAsync();

    [Fact]
    public async Task It_signs_in_as_the_mailbox_and_reads_the_settings()
    {
        var header = "";
        _answer = context =>
        {
            header = context.Request.Headers.Authorization.ToString();
            return Results.Text("""{"Forward":{"enabled":1,"forwardAddress":["a@example.net"]}}""", "text/plain");
        };
        Assert.Equal(["a@example.net"], (await Source().FindAsync("mailcow", Me, _token))!.Forwarding!.Addresses);
        Assert.Equal($"Basic {Convert.ToBase64String(Encoding.UTF8.GetBytes("me@example.org:app-password"))}", header);
    }

    [Fact]
    public async Task Without_the_file_nobody_notices()
    {
        Assert.Null(await Source().FindAsync("mailcow", Me, _token));
        foreach (var answer in new[] { Results.Text("native component method: <0x0>"), Results.Text("[]"), Results.Text("""{"something":"else"}"""), Results.Unauthorized(), Results.Redirect("https://elsewhere.example/") })
        {
            _answer = _ => answer;
            Assert.Null(await Source().FindAsync("mailcow", Me, _token));
        }

        await _web.StopAsync(_token);
        Assert.Null(await Source().FindAsync("mailcow", Me, _token));
    }

    [Fact]
    public async Task Another_server_is_not_asked()
    {
        _answer = _ => throw new InvalidOperationException("It was asked.");
        Assert.Null(await Source(DavDialect.Generic).FindAsync("mailcow", Me, _token));
        Assert.Null(await Source().FindAsync("unknown", Me, _token));
    }

    private SogoSettingsSource Source(DavDialect dialect = DavDialect.Sogo) => new(new Dictionary<string, DavOptions> { ["mailcow"] = new() { BaseUrl = _address, Dialect = dialect } });
}
