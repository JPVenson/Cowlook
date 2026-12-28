using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Cowlook.Core.Identifiers;
using Cowlook.Server.Services;
using Cowlook.Server.Services.Mail;
using Xunit;

namespace Cowlook.Integration.Tests;

/// <summary>Addresses from mail lead to the public Internet and nowhere else (architecture/10, section 7).</summary>
public sealed class RemoteImageClientTests
{
    private static readonly byte[] Png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");
    private static readonly PrincipalId Person = new(Guid.NewGuid());
    private static readonly IPAddress Internet = IPAddress.Loopback;
    private static readonly IPAddress Inside = IPAddress.Parse("127.0.0.2");
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("http://127.0.0.1:{0}/"), InlineData("http://localhost:{0}/"), InlineData("http://2130706433:{0}/"), InlineData("http://0x7f000001:{0}/"), InlineData("http://0x7f.1:{0}/")]
    [InlineData("http://0177.0.0.1:{0}/"), InlineData("http://127.1:{0}/"), InlineData("http://[::1]:{0}/"), InlineData("http://[::ffff:127.0.0.1]:{0}/"), InlineData("http://[::ffff:7f00:1]:{0}/")]
    [InlineData("http://0.0.0.0:{0}/"), InlineData("http://%31%32%37.0.0.1:{0}/"), InlineData("http://１２７.0.0.1:{0}/"), InlineData("http://127。0。0。1:{0}/"), InlineData("http://user@localhost:{0}/")]
    [InlineData("ftp://localhost:{0}/"), InlineData("file:///etc/passwd"), InlineData("gopher://localhost:{0}/"), InlineData("data:image/png;base64,iVBORw0KGgo=")]
    public async Task No_way_of_writing_an_inner_address_opens_a_connection(string form)
    {
        await using var inner = new Listener(IPAddress.IPv6Any, _ => Answer(Png));
        using var client = new RemoteImageClient([], [], OutboundGuard.IsPublic);
        if (Uri.TryCreate(string.Format(null, form, inner.Port), UriKind.Absolute, out var target))
        {
            Assert.Null(await client.FetchAsync(Person, target, _token));
        }

        Assert.Equal(0, inner.Connections);
    }

    [Fact]
    public async Task Only_the_usual_ports_are_asked()
    {
        using var client = new RemoteImageClient([], []);
        Assert.Null(await client.FetchAsync(Person, new("http://192.0.2.1:8080/"), _token));
        Assert.Null(await client.FetchAsync(Person, new("https://192.0.2.1:80/"), _token));
    }

    [Fact]
    public async Task A_redirect_does_not_lead_inside_and_not_around_in_circles()
    {
        await using var inner = new Listener(Inside, _ => Answer(Png));
        await using var outer = new Listener(Internet, path => path switch
        {
            "/ok" => Answer(Png),
            "/once" => Redirect("/ok"),
            "/in" => Redirect($"http://127.0.0.2:{inner.Port}/"),
            "/own" => Redirect("http://MAIL.example.:80/"),
            "/file" => Redirect("file:///etc/passwd"),
            _ => Redirect($"{path}x")
        });
        using var client = new RemoteImageClient(["mail.example"], [], address => address.Equals(Internet));
        Assert.Equal("image/png", (await FetchAsync("/ok"))?.MediaType);
        Assert.Equal("image/png", (await FetchAsync("/once"))?.MediaType);
        foreach (var path in new[] { "/in", "/own", "/file", "/circle" })
        {
            Assert.Null(await FetchAsync(path));
        }

        Assert.Equal(0, inner.Connections);
        Assert.Null(await client.FetchAsync(Person, new($"http://mail.example.:{outer.Port}/ok"), _token));

        // A network the operator has named is as good as an inner one.
        using var strict = new RemoteImageClient([], [IPNetwork.Parse("127.0.0.0/24")], _ => true);
        Assert.Null(await strict.FetchAsync(Person, outer.At("/ok"), _token));

        Task<(byte[] Content, string MediaType)?> FetchAsync(string path) => client.FetchAsync(Person, outer.At(path), _token);
    }

    [Fact]
    public async Task Too_much_and_too_slow_ends_with_nothing()
    {
        var large = new byte[(10 << 20) + 1];
        Png.CopyTo(large, 0);
        await using var outer = new Listener(Internet, path => path switch
        {
            "/large" => Answer(large),
            "/endless" => [.. "HTTP/1.1 200 OK\r\n\r\n"u8, .. large],
            "/bomb" => Answer(Compress(large), "Content-Encoding: gzip\r\n"),
            "/liar" => Answer("<svg xmlns=\"http://www.w3.org/2000/svg\"/>"u8.ToArray(), "Content-Type: image/png\r\n"),
            "/headers" => Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nX: {new string('x', 100_000)}\r\n\r\n"),
            "/silent" => null,
            _ => Redirect($"{path}x", TimeSpan.FromMilliseconds(400))
        });
        using var client = new RemoteImageClient([], [], address => address.Equals(Internet), TimeSpan.FromSeconds(1));
        foreach (var path in new[] { "/large", "/endless", "/bomb", "/liar", "/headers" })
        {
            Assert.Null(await client.FetchAsync(Person, outer.At(path), _token));
        }

        // The limit is for the whole way. Four redirects of 0.4 seconds each would be longer.
        foreach (var path in new[] { "/silent", "/slow" })
        {
            var watch = Stopwatch.StartNew();
            Assert.Null(await client.FetchAsync(Person, outer.At(path), _token));
            Assert.InRange(watch.Elapsed.TotalSeconds, 0.5, 1.5);
        }
    }

    [Fact]
    public async Task Whoever_opens_a_newsletter_with_many_pictures_keeps_nobody_else_waiting()
    {
        await using var slow = new Listener(Internet, _ => null);
        await using var quick = new Listener(Internet, _ => Answer(Png));
        using var client = new RemoteImageClient([], [], address => address.Equals(Internet), TimeSpan.FromSeconds(2));
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(_token);
        var newsletter = Enumerable.Range(0, 60).Select(number => client.FetchAsync(Person, slow.At($"/{number}"), stop.Token)).ToArray();
        var watch = Stopwatch.StartNew();
        Assert.NotNull(await client.FetchAsync(new(Guid.NewGuid()), quick.At("/ok"), _token));
        Assert.InRange(watch.Elapsed.TotalSeconds, 0, 1);
        await stop.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Task.WhenAll(newsletter));
    }

    private static byte[] Answer(byte[] body, string headers = "") => [.. Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\n{headers}Content-Length: {body.Length}\r\n\r\n"), .. body];

    private static byte[] Redirect(string target, TimeSpan delay = default)
    {
        Thread.Sleep(delay);
        return Encoding.ASCII.GetBytes($"HTTP/1.1 302 Found\r\nLocation: {target}\r\nContent-Length: 0\r\n\r\n");
    }

    private static byte[] Compress(byte[] content)
    {
        using var target = new MemoryStream();
        using (var gzip = new GZipStream(target, CompressionLevel.Fastest))
        {
            gzip.Write(content);
        }

        return target.ToArray();
    }

    /// <summary>A web server that says exactly what it is told, or nothing at all, and counts who comes.</summary>
    private sealed class Listener : IAsyncDisposable
    {
        private readonly TcpListener _listener;
        private readonly Func<string, byte[]?> _answer;
        private readonly CancellationTokenSource _stop = new();
        private readonly Task _loop;
        private int _connections;

        public Listener(IPAddress address, Func<string, byte[]?> answer)
        {
            _answer = answer;
            _listener = new(address, 0);
            if (address.Equals(IPAddress.IPv6Any))
            {
                _listener.Server.DualMode = true;
            }

            _listener.Start();
            _loop = AcceptAsync();
        }

        public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

        public int Connections => _connections;

        public Uri At(string path) => new($"http://127.0.0.1:{Port}{path}");

        public async ValueTask DisposeAsync()
        {
            await _stop.CancelAsync();
            await _loop;
            _listener.Dispose();
            _stop.Dispose();
        }

        private async Task AcceptAsync()
        {
            while (!_stop.IsCancellationRequested)
            {
                try
                {
                    var client = await _listener.AcceptTcpClientAsync(_stop.Token);
                    Interlocked.Increment(ref _connections);
                    _ = Task.Run(() => ServeAsync(client));
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }

        private async Task ServeAsync(TcpClient client)
        {
            using var connection = client;
            var stream = client.GetStream();
            using var reader = new StreamReader(stream);
            try
            {
                while (await reader.ReadLineAsync(_stop.Token) is { } request)
                {
                    while (await reader.ReadLineAsync(_stop.Token) is { Length: > 0 })
                    {
                    }

                    if (_answer(request.Split(' ')[1]) is not { } answer)
                    {
                        await Task.Delay(Timeout.Infinite, _stop.Token);
                        return;
                    }

                    await stream.WriteAsync(answer, _stop.Token);
                }
            }
            catch (Exception exception) when (exception is IOException or OperationCanceledException)
            {
                // The client had enough.
            }
        }
    }
}
