using System.Net;
using Cowlook.Client.Core.Repositories;
using Cowlook.Client.Core.Services;
using Cowlook.Contracts;
using Xunit;

namespace Cowlook.Tests;

/// <summary>The services of the browser, without a browser and without HTTP.</summary>
public sealed class ClientServiceTests : IDisposable
{
    private readonly FakeNavigator _navigator = new();
    private readonly FakeMailRepository _repository = new();
    private readonly ClientSession _session;
    private readonly MailService _mail;

    public ClientServiceTests()
    {
        _session = new(_navigator);
        _mail = new(_repository, _session);
        _session.Begin(Guid.CreateVersion7());
    }

    public void Dispose() => _session.Dispose();

    [Fact]
    public async Task A_slow_result_cannot_replace_a_newer_search_or_leave_an_old_message_visible()
    {
        await _mail.SelectFolderAsync(Guid.CreateVersion7());
        Assert.Single(_mail.Messages);

        var slow = new TaskCompletionSource<DemoWindow>(TaskCreationOptions.RunContinuationsAsynchronously);
        _repository.Query = query => query.Search == "slow" ? slow.Task : Task.FromResult(FakeMailRepository.Window(query.Search));
        var pending = _mail.SearchAsync("slow", "all");
        Assert.True(_mail.IsLoading);
        Assert.Empty(_mail.Messages);

        await _mail.SearchAsync("newer", "all");
        Assert.False(_mail.IsLoading);
        slow.SetResult(FakeMailRepository.Window("slow"));
        await pending;
        Assert.Equal("newer", Assert.Single(_mail.Messages).Subject);
    }

    [Fact]
    public async Task A_failed_search_shows_an_error_until_the_next_one_succeeds()
    {
        _repository.Query = _ => Task.FromException<DemoWindow>(new HttpRequestException());
        await _mail.SearchAsync("error", "all");
        Assert.True(_mail.HasReadError);
        Assert.Empty(_mail.Messages);

        _repository.Query = query => Task.FromResult(FakeMailRepository.Window(query.Search));
        await _mail.SearchAsync("recovered", "all");
        Assert.False(_mail.HasReadError);
        Assert.Equal("recovered", Assert.Single(_mail.Messages).Subject);
        Assert.Null(_navigator.Destination);
    }

    [Fact]
    public async Task Undo_goes_to_the_folder_the_action_was_applied_in()
    {
        var (first, second) = (Guid.CreateVersion7(), Guid.CreateVersion7());
        await _mail.SelectFolderAsync(first);
        var answer = new TaskCompletionSource<DemoMessageActionResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        _repository.Apply = _ => answer.Task;

        var pending = _mail.ApplyActionAsync([Guid.CreateVersion7()], "archive");
        await _mail.SelectFolderAsync(second);
        answer.SetResult(new(1, "token"));
        await pending;

        Assert.True(_mail.CanUndo);
        Assert.Equal(second, _repository.LastQuery?.FolderId);
        await _mail.UndoLastActionAsync();
        Assert.Equal(new DemoUndoAction(first, "token"), _repository.LastUndo);
        Assert.False(_mail.CanUndo);
    }

    [Fact]
    public async Task A_refused_action_keeps_the_list_and_reports_the_error()
    {
        await _mail.SelectFolderAsync(Guid.CreateVersion7());
        _repository.Apply = _ => Task.FromException<DemoMessageActionResult>(new HttpRequestException());
        await _mail.ApplyActionAsync([Guid.CreateVersion7()], "archive");
        Assert.True(_mail.HasWriteError);
        Assert.False(_mail.IsApplyingAction);
        Assert.Single(_mail.Messages);
        Assert.False(_mail.CanUndo);
    }

    [Theory]
    [InlineData(401, ProblemCodes.Unauthenticated, "login")]
    [InlineData(401, null, "login")]
    [InlineData(403, null, "login")]
    [InlineData(409, ProblemCodes.PrincipalChanged, "reload")]
    public async Task A_lost_session_empties_every_service_and_leaves(int status, string? code, string destination)
    {
        var settings = await FailToSaveAsync(status, code);
        Assert.True(settings.HasWriteError);
        Assert.Equal("system", settings.Theme);
        Assert.Empty(_mail.Folders);
        Assert.Empty(_mail.Messages);
        Assert.Null(_session.PrincipalId);
        Assert.Equal(destination, _navigator.Destination);
    }

    [Theory]
    [InlineData(403, ProblemCodes.CsrfRejected)]
    [InlineData(409, "already-exists")]
    [InlineData(412, ProblemCodes.StateMismatch)]
    [InlineData(429, ProblemCodes.RateLimited)]
    [InlineData(502, null)]
    public async Task Any_other_refusal_is_reported_and_keeps_the_session(int status, string? code)
    {
        var settings = await FailToSaveAsync(status, code);
        Assert.True(settings.HasWriteError);
        Assert.Single(_mail.Folders);
        Assert.NotNull(_session.PrincipalId);
        Assert.Null(_navigator.Destination);
    }

    private async Task<SettingsService> FailToSaveAsync(int status, string? code)
    {
        await _mail.OpenAsync([new(Guid.CreateVersion7(), Guid.CreateVersion7(), "Inbox", null, "inbox", 1, 0)]);
        var problem = code is null ? null : new Problem("", "", status, code, "trace");
        var settings = new SettingsService(new RefusingSettingsRepository(new((HttpStatusCode)status, problem)), _session);
        await settings.SetThemeAsync("dark");
        return settings;
    }

    private sealed class FakeNavigator : INavigator
    {
        public string? Destination { get; private set; }

        public void OpenLogin() => Destination = "login";

        public void Reload() => Destination = "reload";
    }

    private sealed class RefusingSettingsRepository(ApiException refusal) : ISettingsRepository
    {
        public Task<SettingsDocument> SaveAsync(ViewSettingsPatch patch, CancellationToken cancellationToken) =>
            Task.FromException<SettingsDocument>(refusal);
    }

    private sealed class FakeMailRepository : IMailRepository
    {
        public Func<DemoQuery, Task<DemoWindow>> Query { get; set; } = query => Task.FromResult(Window(query.Search));
        public Func<DemoMessageAction, Task<DemoMessageActionResult>> Apply { get; set; } =
            _ => Task.FromResult(new DemoMessageActionResult(1, "token"));
        public DemoQuery? LastQuery { get; private set; }
        public DemoUndoAction? LastUndo { get; private set; }

        public static DemoWindow Window(string subject) => new([new(Guid.CreateVersion7(), "A", "a@example.test", subject, "",
            DateTimeOffset.UnixEpoch, IsUnread: false, IsFlagged: false, "Example")]);

        public Task<FolderListResponse> GetFoldersAsync(CancellationToken cancellationToken) =>
            Task.FromResult(new FolderListResponse([]));

        public Task<DemoWindow> QueryAsync(DemoQuery query, CancellationToken cancellationToken) => Query(LastQuery = query);

        public Task<DemoMessageActionResult> ApplyAsync(DemoMessageAction action, CancellationToken cancellationToken) =>
            Apply(action);

        public Task<DemoMessageActionResult> UndoAsync(DemoUndoAction action, CancellationToken cancellationToken)
        {
            LastUndo = action;
            return Task.FromResult(new DemoMessageActionResult(1));
        }
    }
}
