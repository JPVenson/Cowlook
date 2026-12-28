using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using Cowlook.Core.Providers;
using Cowlook.Providers.Dav.Protocol;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Cowlook.Providers.Dav.Tests.Servers;

/// <summary>A real server of the development machine. Tests that need one skip themselves if it does not answer.</summary>
internal sealed class TestServer : IDisposable
{
    public const string RigPassword = "rig-only-Passw0rd";
    private const string RigAuthority = "/mnt/mailcow-rig/opt/rig-ca/ca.pem";

    private readonly DavClient _client;

    private TestServer(DavOptions options)
    {
        Options = options.Validate();
        _client = new(Options, NullLogger<DavClient>.Instance);
    }

    public DavOptions Options { get; }

    /// <summary>The Radicale container of the development services.</summary>
    public static TestServer Radicale()
    {
        SkipUnlessOpen("Radicale", "127.0.0.1", 5232);
        return new(new() { BaseUrl = new("http://127.0.0.1:5232/"), Dialect = DavDialect.Generic });
    }

    /// <summary>SOGo in the disposable mailcow (scripts/mailcow-rig.sh).</summary>
    public static TestServer Sogo(int maxConcurrentRequests = 4)
    {
        if (!File.Exists(RigAuthority))
        {
            Assert.Skip("The mailcow rig is not mounted. Start it with scripts/mailcow-rig.sh up.");
        }

        SkipUnlessOpen("The mailcow rig", "mail.rig.test", 443);
        return new(new()
        {
            BaseUrl = new("https://mail.rig.test/SOGo/dav/"),
            TrustedRoots = LoadRigAuthority(),
            MaxConcurrentRequests = maxConcurrentRequests
        });
    }

    public static X509Certificate2Collection LoadRigAuthority()
    {
        var roots = new X509Certificate2Collection();
        roots.ImportFromPemFile(RigAuthority);
        return roots;
    }

    public DavSession OpenSession(string address, string password) =>
        new(_client, DavProfile.For(Options.Dialect), new(address, new TestCredentials(address, password)));

    public IGroupwareProviders Open(string address, string password) =>
        new GroupwareProviderFactory(_client, Options, Samples.Parser).Open(new(address, new TestCredentials(address, password)));

    public void Dispose() => _client.Dispose();

    private static void SkipUnlessOpen(string name, string host, int port)
    {
        try
        {
            using var socket = new TcpClient();
            if (socket.ConnectAsync(host, port).Wait(TimeSpan.FromSeconds(2)))
            {
                return;
            }
        }
        catch (AggregateException)
        {
            // Nothing listens there, or the name is unknown.
        }

        Assert.Skip($"{name} does not answer at {host}:{port}.");
    }
}
