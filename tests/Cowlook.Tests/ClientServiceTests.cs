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
        Assert.False(_navigator.HasLeft);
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
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Conflict)]
    public async Task A_session_the_server_no_longer_accepts_empties_every_service_and_opens_the_login(HttpStatusCode status)
    {
        await _mail.OpenAsync([new(Guid.CreateVersion7(), Guid.CreateVersion7(), "Inbox", null, "inbox", 1, 0)]);
        Assert.Single(_mail.Folders);
        var settings = new SettingsService(new RefusingSettingsRepository(status), _session);

        await settings.SetThemeAsync("dark");

        Assert.True(settings.HasWriteError);
        Assert.Equal("system", settings.Theme);
        Assert.Empty(_mail.Folders);
        Assert.Empty(_mail.Messages);
        Assert.Null(_session.PrincipalId);
        Assert.True(_navigator.HasLeft);
    }

    private sealed class FakeNavigator : INavigator
    {
        public bool HasLeft { get; private set; }

        public void OpenLogin() => HasLeft = true;
    }

    private sealed class RefusingSettingsRepository(HttpStatusCode status) : ISettingsRepository
    {
        public Task<SettingsDocument> SaveAsync(ViewSettingsPatch patch, CancellationToken cancellationToken) =>
            Task.FromException<SettingsDocument>(new HttpRequestException(null, null, status));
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
