using System.Net;
using Cowlook.Client.Core.Repositories;
using Cowlook.Client.Core.Services;
using Xunit;

namespace Cowlook.Tests;

public sealed class ReadRetryTests
{
    [Theory]
    [InlineData("GET", "api/v1/folders?accountId=1", 3)]
    [InlineData("POST", "api/v1/messages/query", 3)]
    [InlineData("POST", "api/v1/messages/get", 3)]
    [InlineData("POST", "api/v1/messages/batch", 1)]
    [InlineData("PUT", "api/v1/drafts/1", 1)]
    [InlineData("GET", "api/v1/stream", 1)]
    public async Task Only_reading_is_repeated(string method, string path, int attempts)
    {
        var server = new Server(_ => new(HttpStatusCode.ServiceUnavailable));
        Assert.Equal((HttpStatusCode.ServiceUnavailable, attempts), ((await SendAsync(server, method, path)).StatusCode, server.Bodies.Count));
        Assert.All(server.Bodies, body => Assert.Equal(method == "GET" ? "" : "{}", body));
    }

    [Fact]
    public async Task A_short_absence_is_not_noticed_and_an_answer_is_an_answer()
    {
        var server = new Server(attempt => attempt == 1 ? throw new HttpRequestException("Nobody is there.") : new(HttpStatusCode.OK));
        Assert.Equal((HttpStatusCode.OK, 2), ((await SendAsync(server, "GET", "api/v1/folders")).StatusCode, server.Bodies.Count));
        server = new Server(_ => new(HttpStatusCode.NotFound));
        Assert.Equal((HttpStatusCode.NotFound, 1), ((await SendAsync(server, "GET", "api/v1/folders")).StatusCode, server.Bodies.Count));
        server = new Server(_ => throw new HttpRequestException("Nobody is there."));
        await Assert.ThrowsAsync<HttpRequestException>(() => SendAsync(server, "GET", "api/v1/folders"));
        Assert.Equal(3, server.Bodies.Count);
    }

    [Theory]
    [InlineData("setup.exe", true)]
    [InlineData("invoice.pdf.EXE", true)]
    [InlineData("report.docm", true)]
    [InlineData("setup.exe. ", true)]
    [InlineData("exe", true)]
    [InlineData("report.docx", false)]
    [InlineData("exe.txt", false)]
    [InlineData("notes", false)]
    [InlineData("", false)]
    public void What_can_start_a_program_is_known_by_the_end_of_its_name(string name, bool isRisky) => Assert.Equal(isRisky, RiskyFiles.Contains(name));

    private static async Task<HttpResponseMessage> SendAsync(Server server, string method, string path)
    {
        using var client = new HttpClient(new ReadRetryHandler(new HurriedClock()) { InnerHandler = server }) { BaseAddress = new("http://localhost/") };
        using var request = new HttpRequestMessage(new(method), path) { Content = method == "GET" ? null : new StringContent("{}") };
        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    private sealed class Server(Func<int, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public List<string> Bodies { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Bodies.Add(request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken));
            return answer(Bodies.Count);
        }
    }

    /// <summary>Every pause is over at once.</summary>
    private sealed class HurriedClock : TimeProvider
    {
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) => base.CreateTimer(callback, state, TimeSpan.Zero, period);
    }
}
