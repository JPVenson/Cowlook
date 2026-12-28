using System.Net;
using Cowlook.Client.Core.Repositories;
using Cowlook.Client.Core.Services;
using Cowlook.Contracts;
using Xunit;

namespace Cowlook.Tests;

/// <summary>The services of the browser, without a browser and without HTTP.</summary>
public sealed class ClientServiceTests : IDisposable
{
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;
    private readonly FakeNavigator _navigator = new();
    private readonly FakeMailRepository _repository = new();
    private readonly ClientSession _session;
    private readonly MailService _mail;

    public ClientServiceTests()
    {
        _session = new(_navigator);
        _mail = new(_repository, _session, TimeProvider.System);
        _session.Begin(Guid.CreateVersion7());
    }

    public void Dispose() => _session.Dispose();

    [Fact]
    public async Task A_slow_result_cannot_replace_a_newer_search()
    {
        var slow = new TaskCompletionSource<MessageWindow>(TaskCreationOptions.RunContinuationsAsynchronously);
        await OpenAsync();
        _repository.Query = query => query.Filter?.Text == "old" ? slow.Task : Task.FromResult(FakeMailRepository.Window(query, 1, "new"));
        var first = _mail.ShowAsync(new("old"));
        await _mail.ShowAsync(new("new"));
        slow.SetResult(FakeMailRepository.Window(_repository.LastQuery!, 5, "old"));
        await first;
        Assert.Equal("new", Assert.Single(_mail.LoadedRows).Message.Subject);
        Assert.Equal(1, _mail.Total);
    }

    [Fact]
    public async Task Only_the_pages_on_the_screen_are_read_and_headings_stand_between_the_rows()
    {
        _repository.Groups = [new("today", 0, 3), new("yesterday", 3, 247)];
        _repository.Query = query => Task.FromResult(FakeMailRepository.Window(query, 250, "row", _repository.Groups));
        await OpenAsync();
        Assert.Equal(1, _repository.QueryCount);

        var (entries, total) = await _mail.ReadAsync(0, 6, _token);
        Assert.Equal(252, total);
        Assert.Equal(["today", null, null, null, "yesterday", null], entries.Select(entry => entry.GroupKey));
        Assert.Equal([0, 0, 1, 2, 3, 3], entries.Select(entry => entry.Position));
        Assert.Equal(1, _repository.QueryCount);

        // Lines 241 to 252 are rows 239 to 249, which are on the third page.
        (entries, _) = await _mail.ReadAsync(241, 50, _token);
        Assert.Equal(Enumerable.Range(239, 11), entries.Select(entry => entry.Position));
        Assert.All(entries, entry => Assert.Equal($"row {entry.Position}", entry.Row!.Message.Subject));
        Assert.Equal(2, _repository.QueryCount);
        await Task.WhenAll(_mail.ReadAsync(100, 20, _token), _mail.ReadAsync(110, 20, _token));
        Assert.Equal(3, _repository.QueryCount);
    }

    [Fact]
    public async Task Pages_of_a_list_that_has_changed_are_never_mixed()
    {
        var state = "a";
        _repository.Query = query => Task.FromResult(FakeMailRepository.Window(query, 150, state) with { QueryState = state });
        await OpenAsync();
        state = "b";
        var (entries, _) = await _mail.ReadAsync(95, 10, _token);
        Assert.Equal(10, entries.Count);
        Assert.All(entries, entry => Assert.StartsWith("b", entry.Row!.Message.Subject));
    }

    [Fact]
    public async Task A_failed_read_is_reported_and_can_be_repeated()
    {
        _repository.Query = _ => Task.FromException<MessageWindow>(new HttpRequestException());
        await OpenAsync();
        Assert.True(_mail.HasReadError);
        Assert.Empty((await _mail.ReadAsync(0, 10, _token)).Entries);
        _repository.Query = query => Task.FromResult(FakeMailRepository.Window(query, 1, "back"));
        await _mail.ShowAsync(_mail.View);
        Assert.False(_mail.HasReadError);
        Assert.Single((await _mail.ReadAsync(0, 10, _token)).Entries);
    }

    [Fact]
    public async Task Undoing_moves_messages_back_to_where_each_came_from()
    {
        await OpenAsync();
        var (a, b, inbox, trash) = (Guid.NewGuid(), Guid.NewGuid(), _mail.Folder!.Id, Guid.NewGuid());
        _repository.Answer = new(2, [new(a, trash, inbox), new(b, trash, inbox)]);
        await _mail.ApplyAsync([_mail.LoadedRows[0].RowId], new("delete"));
        Assert.Equal(inbox, _repository.LastBatch!.Target.SourceFolderId);
        Assert.True(_mail.CanUndo);
        await _mail.UndoAsync();
        Assert.Equal(("move", inbox, trash), (_repository.LastBatch!.Action.Type, _repository.LastBatch.Action.FolderId, _repository.LastBatch.Target.SourceFolderId));
        Assert.Equal([a, b], _repository.LastBatch.Target.MessageIds!);
        Assert.False(_mail.CanUndo);

        // What is gone for good cannot come back.
        await _mail.ReadAsync(0, 10, _token);
        _repository.Answer = new(1, [new(a, null, trash)]);
        await _mail.ApplyAsync([_mail.LoadedRows[0].RowId], new("delete", IsPermanent: true));
        Assert.False(_mail.CanUndo);
    }

    [Fact]
    public async Task A_change_elsewhere_reloads_only_the_open_folder()
    {
        await OpenAsync();
        var reloads = 0;
        _mail.ListChanged += () => reloads++;
        _mail.NoteMessagesChanged([Guid.NewGuid()]);
        Assert.Equal(0, reloads);
        _mail.NoteMessagesChanged([_mail.Folder!.Id]);
        _mail.NoteMessagesChanged(null);
        Assert.Equal(2, reloads);
    }

    [Fact]
    public async Task A_range_of_rows_is_ticked_from_the_last_one()
    {
        _repository.Query = query => Task.FromResult(FakeMailRepository.Window(query, 10, "row"));
        await OpenAsync();
        var rows = _mail.LoadedRows.Select(row => row.RowId).ToArray();
        var selection = new SelectionService(_mail, _session);
        selection.Toggle(rows[6]);
        selection.ExtendTo(rows[3]);
        Assert.Equal(rows[3..7].Order(), selection.RowIds.Order());
        selection.Toggle(rows[4]);
        Assert.Equal(3, selection.RowIds.Count);
        selection.SelectAll();
        Assert.Equal(10, selection.RowIds.Count);
        selection.Clear();
        Assert.Empty(selection.RowIds);
    }

    private Task OpenAsync() => _mail.OpenAsync([new(Guid.CreateVersion7(), Guid.CreateVersion7(), "Inbox", null, "inbox", 1, 0)]);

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
        Assert.Empty(_mail.LoadedRows);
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
        await OpenAsync();
        var problem = code is null ? null : new Problem("", "", status, code, "trace");
        var settings = new SettingsService(new RefusingSettingsRepository(new((HttpStatusCode)status, problem)), _session);
        await settings.SetThemeAsync("dark");
        return settings;
    }

    internal sealed class FakeNavigator : INavigator
    {
        public string? Destination { get; private set; }

        public void Leave(string address) => Destination = address;

        public void Reload() => Destination = "reload";
    }

    private sealed class RefusingSettingsRepository(ApiException refusal) : ISettingsRepository
    {
        public Task<SettingsDocument> GetAsync(CancellationToken cancellationToken) => Task.FromException<SettingsDocument>(refusal);

        public Task<SettingsDocument> SaveAsync(ViewSettingsPatch patch, CancellationToken cancellationToken) =>
            Task.FromException<SettingsDocument>(refusal);
    }

    internal sealed class FakeMailRepository : IMailRepository
    {
        public Task<MailboxStorage> GetStorageAsync(Guid accountId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public FakeMailRepository() => Query = query => Task.FromResult(Window(query, 1, "row"));

        public Func<MessageQuery, Task<MessageWindow>> Query { get; set; }
        public IReadOnlyList<MessageGroup>? Groups { get; set; }
        public MessageBatchResponse Answer { get; set; } = new(0, []);

        /// <summary>Why the server does not carry out an action. Null if it does.</summary>
        public ApiException? Refusal { get; set; }
        public MessageQuery? LastQuery { get; private set; }
        public MessageBatchRequest? LastBatch { get; private set; }
        public int QueryCount { get; private set; }

        public static MessageWindow Window(MessageQuery query, int total, string subject, IReadOnlyList<MessageGroup>? groups = null) => new("state", total, query.Position, false,
            [.. Enumerable.Range(query.Position, Math.Max(0, Math.Min(query.Limit, total - query.Position))).Select(position => new MessageRow(
                new(position + 1, 0, 0, new byte[8]), Message(total == 1 ? subject : $"{subject} {position}")))], groups, IsComplete: true);

        public Task<MessageWindow> QueryAsync(MessageQuery query, CancellationToken cancellationToken)
        {
            QueryCount++;
            return Query(LastQuery = query);
        }

        public Task<MessageBatchResponse> ApplyAsync(MessageBatchRequest request, CancellationToken cancellationToken)
        {
            LastBatch = request;
            return Refusal is null ? Task.FromResult(Answer) : Task.FromException<MessageBatchResponse>(Refusal);
        }

        public Task<IReadOnlyList<FolderSummary>> ListFoldersAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<FolderSummary>>([]);
        public Task<FolderSummary> CreateFolderAsync(FolderCreateRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<FolderSummary> ChangeFolderAsync(Guid id, FolderChangeRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task DeleteFolderAsync(Guid id, Guid? parentId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task EmptyFolderAsync(Guid id, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task MarkFolderReadAsync(Guid id, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<MessageSummary>> ListAsync(IReadOnlyList<Guid> ids, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<MessageDetail> GetAsync(Guid id, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<MessageBody> GetBodyAsync(Guid id, bool showRemote, bool asText, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task TrustSenderAsync(string address, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<Category>> ListCategoriesAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<Category>> ReplaceCategoriesAsync(IReadOnlyList<Category> categories, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task UnsubscribeAsync(Guid id, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<string>> ListTrustedSendersAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task DistrustSenderAsync(string address, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<ThreadResponse> GetThreadAsync(Guid id, CancellationToken cancellationToken) => throw new NotSupportedException();

        private static MessageSummary Message(string subject) => new(Guid.CreateVersion7(), Guid.Empty, Guid.Empty, Guid.Empty, "mail", subject, null, [], 0,
            DateTimeOffset.UnixEpoch, null, 1, "", false, false, false, false, false, false, "normal", false, false, []);
    }
}
