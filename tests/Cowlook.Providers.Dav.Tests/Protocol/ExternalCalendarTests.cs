using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using Cowlook.Core.Calendar;
using Cowlook.Core.Providers;
using Cowlook.Providers.Dav.Protocol;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using static Cowlook.Providers.Dav.Tests.Protocol.ScriptedServer;

namespace Cowlook.Providers.Dav.Tests.Protocol;

/// <summary>Where the calendars of a server are that a person has named.</summary>
public sealed class ExternalCalendarTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("https://caldav.example.com/", "https://p12-caldav.example.com:443/7/calendars/", true)]
    [InlineData("https://example.com/", "https://calendars.example.com/7/", true)]
    [InlineData("https://caldav.example.com/", "https://caldav.example.org/7/", false)]
    [InlineData("https://caldav.example.com/", "https://evil-example.com/7/", false)]
    [InlineData("https://example.com/", "https://other.com/7/", false)]
    [InlineData("https://192.0.2.7/", "https://0.2.7/", false)]
    public void Calendars_on_a_neighbouring_host_are_followed_and_others_are_not(string address, string home, bool isFollowed)
    {
        var homes = new DavHomes("/7/principal/", [], [], []) { CalendarHomeElsewhere = new(home) };
        if (isFollowed)
        {
            Assert.Equal(new Uri(home), ExternalCalendarFactory.FindBetterAddress(new(address), homes));
        }
        else
        {
            Assert.Equal(ProviderErrorKind.Rejected, Assert.Throws<ProviderException>(() => ExternalCalendarFactory.FindBetterAddress(new(address), homes)).Kind);
        }
    }

    [Fact]
    public async Task Sogo_is_recognised_by_its_path_and_spoken_to_in_its_own_way()
    {
        await using var server = await StartAsync();
        server.Handler = (context, _) => context.Request.Path.Value switch
        {
            "/.well-known/caldav" => ReplyMultistatus(context, Resource("/.well-known/caldav", "<d:current-user-principal><d:href>/SOGo/dav/ann@example.org/</d:href></d:current-user-principal>")),
            "/SOGo/dav/ann@example.org/" => ReplyMultistatus(context, Resource("/SOGo/dav/ann@example.org/", "<c:calendar-home-set><d:href>/SOGo/dav/ann@example.org/Calendar/</d:href></c:calendar-home-set>")),
            "/SOGo/dav/ann@example.org/Calendar/" => ReplyMultistatus(context, Resource("/SOGo/dav/ann@example.org/Calendar/personal/", "<d:resourcetype><d:collection/><c:calendar/></d:resourcetype><d:displayname>Mine</d:displayname>")),
            _ => Reply(context, 404)
        };
        using var opened = await Factory().OpenAsync(new(server.BaseUrl, "/"), new("ann@example.org", "secret"), Token);
        var calendar = Assert.Single(await opened.Provider.ListCalendarsAsync(Token));
        Assert.Equal("/SOGo/dav/ann@example.org/Calendar/personal/", calendar.Key);

        // SOGo stores floating times as UTC. Only the dialect for it knows that.
        Assert.False(calendar.Capabilities.HasFlag(CalendarCapabilities.FloatingTimes));
        Assert.All(server.Requests, request => Assert.NotNull(request.Authorization));
    }

    [Fact]
    public async Task A_password_goes_nowhere_without_encryption() => Assert.Equal(ProviderErrorKind.Rejected,
        (await Assert.ThrowsAsync<ProviderException>(() => Factory().OpenAsync(new("http://calendar.example/"), new("ann", "secret"), Token))).Kind);

    internal static ExternalCalendarFactory Factory(X509Certificate2Collection? roots = null) => new(Samples.Parser, NullLogger<DavClient>.Instance, async (context, cancellationToken) =>
    {
        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp);
        await socket.ConnectAsync(context.DnsEndPoint, cancellationToken);
        return new NetworkStream(socket, ownsSocket: true);
    }, roots);
}
