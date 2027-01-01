using System.Reflection;
using Cowlook.Client.Core.Repositories;
using Cowlook.Client.Core.Services;
using Cowlook.Contracts;
using Xunit;

namespace Cowlook.Tests;

public sealed class HtmlCheckTests : IDisposable
{
    private readonly ManualClock _clock = new(new(2026, 12, 31, 10, 0, 0, TimeSpan.Zero), TimeZoneInfo.Utc);
    private readonly Server _server;
    private readonly HtmlCheck _check;

    public HtmlCheckTests()
    {
        var compose = DispatchProxy.Create<IComposeService, Server>();
        _server = (Server)(object)compose;
        _check = new(compose, _clock);
    }

    public void Dispose() => _check.Dispose();

    [Fact]
    public async Task Only_the_last_of_several_changes_is_checked_and_only_after_a_pause()
    {
        var first = _check.FollowAsync("<p>H", null);
        _clock.Advance(HtmlCheck.TypingPause / 2);
        var second = _check.FollowAsync("<p>Hi<script>", null);
        Assert.False(await first);
        _clock.Advance(HtmlCheck.TypingPause / 2);
        Assert.Empty(_server.Asked);
        _clock.Advance(HtmlCheck.TypingPause);
        Assert.True(await second);
        Assert.Equal("<p>Hi<script>", Assert.Single(_server.Asked));
        Assert.Equal("<script>", Assert.Single(_check.Removed));
    }

    [Theory]
    [InlineData("offline", false, null)]
    [InlineData(ProblemCodes.RateLimited, false, null)]
    [InlineData(ProblemCodes.TextRefused, true, ProblemCodes.TextRefused)]
    public async Task Somebody_who_writes_only_hears_what_the_text_is_to_blame_for(string problem, bool isShown, string? shown)
    {
        _server.Problem = problem;
        var check = _check.FollowAsync("<p>Hi", null);
        _clock.Advance(HtmlCheck.TypingPause);
        Assert.Equal((isShown, shown), (await check, _check.Problem));

        // Whoever is done waits for the answer and is told why there is none.
        Assert.Null(await _check.CleanAsync("<p>Hi", null));
        Assert.Equal(problem, _check.Problem);
        _server.Problem = null;
        Assert.Equal("<p>Hi</p>", await _check.CleanAsync("<p>Hi", null));
        Assert.Null(_check.Problem);
    }

    [Fact]
    public async Task A_long_text_is_only_checked_at_the_end()
    {
        var text = new string('x', HtmlCheck.LongestWhileWriting + 1);
        var check = _check.FollowAsync(text, null);
        _clock.Advance(HtmlCheck.TypingPause);
        Assert.False(await check);
        Assert.Empty(_server.Asked);
        Assert.NotNull(await _check.CleanAsync(text, null));
    }

    [Fact]
    public Task A_message_the_server_cannot_read_says_so_until_it_can() => OneThread.RunAsync(async () =>
    {
        var repository = DispatchProxy.Create<IComposeRepository, Drafts>();
        var drafts = (Drafts)(object)repository;
        using var session = new ClientSession(new ClientServiceTests.FakeNavigator());
        var compose = new ComposeService(repository, new SenderService(DispatchProxy.Create<ISenderRepository, Drafts>(), session, null!), null!, null!, session, _clock);
        await compose.OpenAsync(Guid.CreateVersion7());
        var message = Assert.Single(compose.Sessions);
        compose.ShowHtml(message, true);
        drafts.Refuses = true;
        compose.Edit(message, content => content with { Html = "<div><div>" });
        Assert.False(await compose.SaveAsync(message));
        Assert.Equal((SaveState.Failed, ProblemCodes.TextRefused), (message.State, message.Problem));
        Assert.Equal((null, ProblemCodes.TextRefused), await compose.CleanHtmlAsync(message.Html, message.Id, TestContext.Current.CancellationToken));

        // Nobody asks again before the text is another one.
        var asked = drafts.Saves;
        _clock.Advance(TimeSpan.FromMinutes(5));
        Assert.Equal(asked, drafts.Saves);
        drafts.Refuses = false;
        compose.Edit(message, content => content with { Html = "<div>" });
        Assert.True(await compose.SaveAsync(message));
        Assert.Equal((SaveState.Saved, null, true), (message.State, message.Problem, message.ShowsHtml));

        // What comes from the server is clean, and nobody goes on writing HTML in it.
        await compose.ResolveConflictAsync(message, keepsMine: false);
        Assert.False(message.ShowsHtml);
    });

    public class Server : DispatchProxy
    {
        public List<string> Asked { get; } = [];
        public string? Problem { get; set; }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            Assert.Equal(nameof(IComposeService.CleanHtmlAsync), targetMethod!.Name);
            var html = (string)args![0]!;
            Asked.Add(html);
            return Task.FromResult<(CleanedText?, string?)>(Problem is null ? (new($"{html}</p>", html.Contains("<script>", StringComparison.Ordinal) ? ["<script>"] : []), null) : (null, Problem));
        }
    }

    public class Drafts : DispatchProxy
    {
        public bool Refuses { get; set; }
        public int Saves { get; private set; }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            switch (targetMethod!.Name)
            {
                case nameof(IComposeRepository.GetAsync) when targetMethod.DeclaringType == typeof(IComposeRepository):
                    return Task.FromResult(Create((Guid)args![0]!, "<p>Hi</p>"));
                case nameof(IComposeRepository.SaveAsync):
                    Saves++;
                    return SaveAsync((Guid)args![0]!, (DraftContent)args[1]!);
                case nameof(IComposeRepository.CleanAsync):
                    return Task.FromException<CleanedText>(Refusal());
                default:
                    var type = targetMethod.ReturnType;
                    return type == typeof(Task) ? Task.CompletedTask : typeof(Task).GetMethod(nameof(Task.FromException), 1, [typeof(Exception)])!.MakeGenericMethod(type.GetGenericArguments()[0]).Invoke(null, [new HttpRequestException()]);
            }
        }

        /// <summary>A server never answers at once.</summary>
        private async Task<Draft> SaveAsync(Guid id, DraftContent content)
        {
            await Task.Yield();
            return Refuses ? throw Refusal() : Create(id, content.Html);
        }

        private static ApiException Refusal() => new(System.Net.HttpStatusCode.UnprocessableEntity, new("urn", "Refused", 422, ProblemCodes.TextRefused, "", false));

        private static Draft Create(Guid id, string html) => new(id, Guid.Empty, "\"2\"", "new", null, new(null, "bob@example.test"), [], [], [], "Hello", html, "normal", [], default);
    }
}
