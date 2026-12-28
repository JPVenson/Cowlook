using Cowlook.Core.Calendar;
using Cowlook.Core.Providers;
using Microsoft.AspNetCore.Http;
using Xunit;
using static Cowlook.Providers.Dav.Tests.Protocol.ScriptedServer;

namespace Cowlook.Providers.Dav.Tests.Protocol;

/// <summary>A connection that breaks during a write leaves open whether the write took effect.</summary>
public sealed class LostConnectionTests : IAsyncLifetime
{
    private const string Collection = "/dav/home/work/";
    private const string Key = Collection + "a.ics";

    private ScriptedServer _server = null!;
    private (string Text, int Version)? _stored;
    private int _breaks;
    private bool _breaksAfterwards;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private ICalendarProvider Calendars => _server.Open(DavDialect.Generic).Calendars;

    private int Writes => _server.Requests.Count(request => request.Method is "PUT" or "DELETE");

    public async ValueTask InitializeAsync()
    {
        _server = await StartAsync();
        _server.Handler = AnswerAsync;
    }

    public ValueTask DisposeAsync() => _server.DisposeAsync();

    [Fact]
    public async Task Reading_is_tried_once_more()
    {
        _stored = (Event("one"), 1);
        var calendars = Calendars;
        await calendars.GetInfoAsync(Token);
        _breaks = 1;
        Assert.Single((await calendars.FetchAsync(Collection, [Key], Token)).Objects);
        _breaks = 2;
        var failure = await Assert.ThrowsAsync<ProviderException>(() => calendars.FetchAsync(Collection, [Key], Token));
        Assert.Equal(ProviderErrorKind.ConnectionLost, failure.Kind);
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 2)]
    public async Task A_new_object_is_written_once(bool breaksAfterwards, int writes)
    {
        (_breaks, _breaksAfterwards) = (1, breaksAfterwards);
        var result = await Calendars.CreateAsync(new(Collection, "a", PayloadFormat.ICalendar, Event("one")), Token);
        Assert.Equal((WriteOutcome.Applied, "\"1\"", writes), (result.Outcome, result.Current!.Version, Writes));
    }

    [Fact]
    public async Task An_update_without_effect_is_repeated_with_its_condition()
    {
        _stored = (Event("one"), 1);
        _breaks = 1;
        var result = await Calendars.UpdateAsync(new(Key, "\"1\"", PayloadFormat.ICalendar, Event("two")), Token);
        Assert.Equal((WriteOutcome.Applied, "\"2\"", 2), (result.Outcome, result.Current!.Version, Writes));
        Assert.All(_server.Requests.Where(request => request.Method == "PUT"), request => Assert.Equal("\"1\"", request.IfMatch));
    }

    [Fact]
    public async Task An_update_that_probably_took_effect_is_left_to_the_caller()
    {
        _stored = (Event("one"), 1);
        (_breaks, _breaksAfterwards) = (1, true);
        var result = await Calendars.UpdateAsync(new(Key, "\"1\"", PayloadFormat.ICalendar, Event("two")), Token);
        Assert.Equal((WriteOutcome.Unconfirmed, "\"2\"", 1), (result.Outcome, result.Current!.Version, Writes));
        Assert.Equal("two", Samples.ReadEvent(result.Current.Raw).Title);
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 2)]
    public async Task An_object_is_deleted_once(bool breaksAfterwards, int writes)
    {
        _stored = (Event("one"), 1);
        (_breaks, _breaksAfterwards) = (1, breaksAfterwards);
        var result = await Calendars.DeleteAsync(Key, "\"1\"", Token);
        Assert.Equal((WriteOutcome.Applied, writes), (result.Outcome, Writes));
        Assert.Null(_stored);
    }

    [Fact]
    public async Task A_second_failure_is_reported()
    {
        _stored = (Event("one"), 1);
        var calendars = Calendars;
        await calendars.GetInfoAsync(Token);
        _server.Handler = (context, body) =>
        {
            if (context.Request.Method == "PUT")
            {
                context.Abort();
                return Task.CompletedTask;
            }

            return AnswerAsync(context, body);
        };
        var failure = await Assert.ThrowsAsync<ProviderException>(() =>
            calendars.UpdateAsync(new(Key, "\"1\"", PayloadFormat.ICalendar, Event("two")), Token));
        Assert.Equal((ProviderErrorKind.ConnectionLost, 2), (failure.Kind, Writes));
    }

    private static string Event(string title) => Samples.Event("DTSTART:20270104T090000Z", "SUMMARY:" + title);

    private Task AnswerAsync(HttpContext context, string body)
    {
        if (context.Request.Path == "/dav/")
        {
            return ReplyMultistatus(context, Resource("/dav/", "<c:calendar-home-set><d:href>/dav/home/</d:href></c:calendar-home-set>"));
        }

        var breaks = context.Request.Method is "PUT" or "DELETE" or "REPORT" && _breaks > 0;
        _breaks -= breaks ? 1 : 0;
        if (breaks && !_breaksAfterwards)
        {
            context.Abort();
            return Task.CompletedTask;
        }

        var condition = context.Request.Headers.IfMatch.ToString();
        var isAllowed = condition.Length == 0 ? _stored is null || context.Request.Method is "GET" or "REPORT" or "PROPFIND" : condition == Version();
        var reply = (context.Request.Method, isAllowed) switch
        {
            ("PUT" or "DELETE", true) => () =>
            {
                Apply(context.Request.Method, body);
                return Reply(context, 204);
            }
            ,
            ("PUT" or "DELETE", false) => () => Reply(context, 412),
            ("GET", _) when _stored is { } item => () => Reply(context, 200, item.Text, ("ETag", Version())),
            ("REPORT" or "PROPFIND", _) when _stored is { } item => () =>
                ReplyMultistatus(context, Resource(Key, $"<d:getetag>{Version()}</d:getetag><c:calendar-data>{item.Text}</c:calendar-data>")),
            _ => (Func<Task>)(() => Reply(context, 404))
        };
        if (!breaks)
        {
            return reply();
        }

        // The write takes effect, but its answer never arrives.
        Apply(context.Request.Method, body);
        context.Abort();
        return Task.CompletedTask;
    }

    private void Apply(string method, string body) => _stored = method == "PUT" ? (body, (_stored?.Version ?? 0) + 1) : null;

    private string Version() => $"\"{_stored?.Version}\"";
}
