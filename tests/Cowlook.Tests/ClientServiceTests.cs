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
    public async Task What_could_not_be_read_is_read_when_the_server_is_back()
    {
        await OpenAsync();
        _repository.Query = _ => throw new HttpRequestException("Nobody is there.");
        await _mail.ShowAsync(new("words"));
        var body = new MessageBody(null!, null!, "<p>Hello</p>", "Hello", []);
        var (isThere, asked) = (false, 0);
        _repository.Body = _ => ++asked > 0 && isThere ? body : throw new HttpRequestException("Nobody is there.");
        var reading = new ReadingService(_repository, _session);
        var id = Guid.CreateVersion7();
        reading.GetBody(id);
        Assert.Equal((true, true), (_mail.HasReadError, reading.GetBody(id).HasError));
        (isThere, _repository.Query) = (true, query => Task.FromResult(FakeMailRepository.Window(query, 1, "found")));
        await _mail.RecoverAsync();
        await reading.RecoverAsync();
        Assert.Equal((false, "found"), (_mail.HasReadError, Assert.Single(_mail.LoadedRows).Message.Subject));
        reading.GetBody(id);
        Assert.Equal((body, false), (reading.GetBody(id).Body, reading.GetBody(id).HasError));

        // What works is left alone.
        var before = _repository.LastQuery;
        await _mail.RecoverAsync();
        await reading.RecoverAsync();
        reading.GetBody(id);
        Assert.Equal((before, 2), (_repository.LastQuery, asked));
    }

    [Fact]
    public async Task A_message_says_that_it_is_on_its_way_every_time_it_is_fetched()
    {
        var body = new MessageBody(null!, new("ok", false, false, 0, false, 0, [], false, false, false), "<p>Hello</p>", "Hello", []);
        var reading = new ReadingService(_repository, _session);
        var (id, fails, seen) = (Guid.CreateVersion7(), true, new List<(bool IsLoading, bool HasText, bool HasError)>());
        _repository.Body = _ =>
        {
            Note();
            return fails ? throw new HttpRequestException("Nobody is there.") : body;
        };
        reading.GetBody(id);
        Note();

        // "Try again" takes the error away, and once the text is there it stays while the pictures are fetched.
        fails = false;
        await reading.ReloadBodyAsync(id);
        Note();
        await reading.ReloadBodyAsync(id, showRemote: true);
        Note();
        Assert.Equal([(true, false, false), (false, false, true), (true, false, false), (false, true, false), (true, true, false), (false, true, false)], seen);

        void Note() => seen.Add(reading.GetBody(id) is var open ? (open.IsLoading, open.Body is not null, open.HasError) : default);
    }

    [Fact]
    public async Task What_somebody_has_ticked_stays_known_while_the_list_is_read_again()
    {
        await OpenAsync();
        var row = _mail.LoadedRows[0];
        var slow = new TaskCompletionSource<MessageWindow>();
        _repository.Query = _ => slow.Task;
        _mail.NoteMessagesChanged(null);
        _ = _mail.ReadAsync(0, 10, _token);
        Assert.Empty(_mail.LoadedRows);
        Assert.Equal(row, _mail.FindRow(row.RowId));

        // Another list knows nothing of it.
        _repository.Query = query => Task.FromResult(FakeMailRepository.Window(query, 0, "none"));
        await _mail.ShowAsync(new("words"));
        Assert.Null(_mail.FindRow(row.RowId));
    }

    [Fact]
    public async Task A_receipt_is_asked_for_until_it_has_left()
    {
        var request = new ReceiptRequest(new("Ben", "ben@example.org"), IsFromSender: true);
        _repository.Body = _ => new(null!, new("ok", false, false, 0, false, 0, [], false, false, false, Receipt: request), "", "", []);
        var reading = new ReadingService(_repository, _session);
        var id = Guid.CreateVersion7();
        reading.GetBody(id);
        Assert.Equal(request, reading.GetBody(id).Body!.Info.Receipt);
        _repository.RefusesReceipts = true;
        Assert.False(await reading.AnswerReceiptAsync(id, new(Send: true)));
        Assert.Equal(request, reading.GetBody(id).Body!.Info.Receipt);
        _repository.RefusesReceipts = false;
        Assert.True(await reading.AnswerReceiptAsync(id, new(Send: true)));
        Assert.Null(reading.GetBody(id).Body!.Info.Receipt);

        // A second click finds nobody who asks.
        Assert.True(await reading.AnswerReceiptAsync(id, new(Send: true)));
        Assert.Equal([true, true], _repository.Receipts);
    }

    [Fact]
    public async Task A_search_the_mail_server_could_not_do_is_told_and_can_be_stopped()
    {
        await OpenAsync();
        var slow = new TaskCompletionSource<MessageWindow>(TaskCreationOptions.RunContinuationsAsynchronously);
        _repository.Query = query => query.Filter?.IsInBody == true ? slow.Task : Task.FromResult(FakeMailRepository.Window(query, 1, "known"));
        await _mail.ShowAsync(new("words"));
        _mail.ExtendSearch();
        var reading = _mail.ReadAsync(0, 10, _token);
        Assert.Equal((true, false), (_mail.IsSearchingBodies, _mail.HasBodySearchFailed));
        _mail.StopSearch();
        Assert.False(_mail.IsSearchingBodies);
        slow.SetResult(FakeMailRepository.Window(_repository.LastQuery!, 0, "none"));
        Assert.Equal("known", Assert.Single((await reading).Entries).Row!.Message.Subject);

        // The answer has only what is known without the mail server.
        _mail.ExtendSearch();
        await _mail.ReadAsync(0, 10, _token);
        Assert.Equal((false, true), (_mail.IsSearchingBodies, _mail.HasBodySearchFailed));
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
    public async Task Marking_a_whole_folder_as_read_is_taken_back_by_the_name_the_server_gave_it()
    {
        await OpenAsync();
        var (folder, undo, message) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        (_repository.FolderList, _repository.Answer) = (_mail.Folders, new(1, [new(message, folder, folder)]));
        await _mail.ApplyAsync([_mail.LoadedRows[0].RowId], new("setFlagged", true));

        // Nothing was unread, so the command before it is still the last one.
        await _mail.MarkFolderReadAsync(folder);
        await _mail.UndoAsync();
        Assert.Equal((false, 0, 2), (_mail.CanUndo, _repository.Undone.Count, _repository.Batches.Count));

        _repository.Marked = new(3000, undo);
        await _mail.MarkFolderReadAsync(folder);
        Assert.True(_mail.CanUndo);

        // Opening a message marks it as read without being asked to, and that is no command.
        await _mail.ReadAsync(0, 10, _token);
        await _mail.ApplyAsync([_mail.LoadedRows[0].RowId], new("setRead", true), isByItself: true);
        await _mail.UndoAsync();
        Assert.Equal([(folder, undo)], _repository.Undone);
        Assert.False(_mail.CanUndo);
    }

    [Fact]
    public async Task A_message_is_read_again_until_it_says_when_it_was_answered()
    {
        var asked = 0;
        SentAnswer? reply = null;
        _repository.Body = _ => ++asked > 0 ? new(null!, new("ok", false, false, 0, false, 0, [], false, false, false, Reply: reply), "", "", []) : throw new InvalidOperationException();
        var reading = new ReadingService(_repository, _session);
        var window = FakeMailRepository.Window(new(new([Guid.Empty])), 1, "Question");
        var (row, _) = (window.Items[0], 0);
        await ShowAsync(row);
        await ShowAsync(row);
        Assert.Equal(1, asked);

        // The person has answered meanwhile, and the answer is not in its folder yet.
        var answered = row with { Message = row.Message with { IsAnswered = true } };
        await ShowAsync(answered);
        Assert.Equal(2, asked);
        reply = new(Guid.NewGuid(), DateTimeOffset.UnixEpoch);
        await ShowAsync(answered);
        await ShowAsync(answered);
        Assert.Equal((3, reply), (asked, reading.GetBody(row.Message.Id).Body!.Info.Reply));

        async Task ShowAsync(MessageRow opened)
        {
            await reading.OpenAsync(opened);
            reading.GetBody(opened.Message.Id);
            reading.Close();
        }
    }

    [Fact]
    public async Task Several_actions_are_taken_back_together_in_the_opposite_order()
    {
        await OpenAsync();
        var (a, inbox, archive, row) = (Guid.NewGuid(), _mail.Folder!.Id, Guid.NewGuid(), _mail.LoadedRows[0].RowId);
        _repository.Next = () => _repository.LastBatch!.Action.Type == "move" ? new(1, [new(a, archive, inbox)]) : new(1, [new(a, inbox, inbox)]);
        await _mail.ApplyAllAsync([row], [new("setRead", true), new("move", FolderId: archive)]);
        Assert.Equal(["setRead", "move"], _repository.Batches.Select(batch => batch.Action.Type));
        Assert.All(_repository.Batches, batch => Assert.Equal(inbox, batch.Target.SourceFolderId));

        _repository.Batches.Clear();
        await _mail.UndoAsync();
        Assert.Equal([("move", inbox, null), ("setRead", null, false)], _repository.Batches.Select(batch => (batch.Action.Type, batch.Action.FolderId, batch.Action.Value)));
        Assert.False(_mail.CanUndo);

        // After a failure the rest is left, and what was done can be taken back.
        _repository.Batches.Clear();
        await _mail.ReadAsync(0, 10, _token);
        _repository.Next = () => _repository.Batches.Count == 1 ? new(1, [new(a, inbox, inbox)]) : throw new ApiException(HttpStatusCode.ServiceUnavailable, null);
        await _mail.ApplyAllAsync([_mail.LoadedRows[0].RowId], [new("setRead", true), new("setFlagged", true), new("archive")]);
        Assert.Equal((2, true, true), (_repository.Batches.Count, _mail.HasWriteError, _mail.CanUndo));
        _repository.Batches.Clear();
        _repository.Next = null;
        await _mail.UndoAsync();
        Assert.Equal(["setRead"], _repository.Batches.Select(batch => batch.Action.Type));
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
        var selection = new SelectionService(_mail, _session, TimeProvider.System);
        selection.Toggle(rows[6]);
        selection.ExtendTo(rows[3]);
        Assert.Equal(rows[3..7].Order(), selection.RowIds.Order());
        selection.Toggle(rows[4]);
        Assert.Equal(3, selection.RowIds.Count);
        selection.SelectAll();
        Assert.Equal((10, false), (selection.RowIds.Count, selection.IsWholeList));
        selection.Clear();
        Assert.Empty(selection.RowIds);
    }

    [Fact]
    public async Task A_long_list_is_ticked_as_a_whole_and_done_in_several_requests()
    {
        _repository.Query = query => Task.FromResult(FakeMailRepository.Window(query, 250, "row"));
        await OpenAsync();
        var selection = new SelectionService(_mail, _session, TimeProvider.System);
        selection.SelectAll();
        Assert.Equal((true, 250, 100), (selection.IsWholeList, selection.Count, selection.RowIds.Count));
        var left = _mail.LoadedRows[3].RowId;
        selection.Toggle(left);
        Assert.Equal((249, false, true), (selection.Count, selection.Contains(left), selection.Contains(_mail.LoadedRows[4].RowId)));

        var progress = new List<(int, int)?>();
        var answers = new Queue<MessageBatchResponse>([new(100, [], 149), new(149, [])]);
        _repository.Next = () => answers.Dequeue();
        _mail.Changed += () => progress.Add(_mail.Progress);
        await _mail.ApplyToListAsync(new("archive"), selection.Except, selection.MadeAt);
        var target = _repository.LastBatch!.Target;
        Assert.Equal((null, _mail.Folder!.Id, true, selection.MadeAt), (target.MessageIds, target.List!.Scope.FolderIds![0], target.List.CollapseThreads, target.List.Filter!.Before));
        Assert.Equal([left], target.List.Except!);
        Assert.Equal([(100, 249), (249, 249)], progress.OfType<(int, int)>().Distinct());
        Assert.Equal((false, false), (_mail.CanUndo, _mail.IsApplyingAction));

        // Another list starts with nothing.
        await _mail.ShowAsync(new(Filter: "unread"));
        Assert.Equal((false, 0), (selection.IsWholeList, selection.Count));
    }

    [Fact]
    public async Task Messages_go_on_into_another_mailbox_until_all_are_there()
    {
        _repository.Query = query => Task.FromResult(FakeMailRepository.Window(query, 3, "row"));
        await OpenAsync();
        var (progress, asked) = (new List<(int, int)?>(), 0);
        var (ids, from) = (_mail.LoadedRows.Select(row => row.RowId).ToArray(), _mail.Folder!.Id);
        var answers = new Queue<MessageBatchResponse>([new(2, [new(ids[0], null, from), new(ids[1], null, from)], 1), new(1, [new(ids[2], null, from)])]);
        _repository.Next = () => { asked++; return answers.Dequeue(); };
        _mail.Changed += () => progress.Add(_mail.Progress);
        await _mail.ApplyAsync(ids, new("move", FolderId: Guid.CreateVersion7()));
        Assert.Equal(2, asked);
        Assert.Equal([(2, 3)], progress.OfType<(int, int)>().Distinct());

        // Nothing here knows the messages by their new ids, so there is no way back with one key.
        Assert.Equal((false, false, null), (_mail.CanUndo, _mail.IsApplyingAction, _mail.Progress));

        // A mailbox that takes nothing any more is not asked for ever.
        (asked, _repository.Next) = (0, () => { asked++; return new(0, [], 3); });
        await _mail.ApplyAsync(ids, new("move", FolderId: Guid.CreateVersion7()));
        Assert.Equal((1, true), (asked, _mail.HasWriteError));
    }

    [Fact]
    public async Task A_conversation_opens_in_the_list_and_a_closed_group_is_passed_over()
    {
        _repository.Groups = [new("today", 0, 2), new("yesterday", 2, 2), new("lastWeek", 4, 2)];
        _repository.Query = query => Task.FromResult(FakeMailRepository.Window(query, 6, "row", _repository.Groups));
        await OpenAsync();
        var rows = _mail.LoadedRows;
        _repository.Thread = id => new(id, [rows[4].Message, rows[1].Message]);
        await _mail.ToggleConversationAsync(rows[1].RowId);
        _mail.ToggleGroup("yesterday");
        var (entries, total) = await _mail.ReadAsync(0, 50, _token);
        Assert.Equal(9, total);
        Assert.Equal(["today", "row 0", "row 1", "> row 1", "> row 4", "yesterday", "lastWeek", "row 4", "row 5"],
            entries.Select(entry => entry.GroupKey ?? (entry.Child is { } child ? $"> {child.Subject}" : entry.Row!.Message.Subject)));
        Assert.Equal(rows[4].RowId, _mail.FindNeighbour(rows[1].RowId, 1)!.RowId);
        Assert.Equal(rows[1].RowId, _mail.FindNeighbour(rows[4].RowId, -1)!.RowId);

        // Somebody closes it while it is read again. It stays closed.
        var late = new TaskCompletionSource<ThreadResponse>();
        _repository.LateThread = late.Task;
        _mail.NoteMessagesChanged(null);
        await _mail.ReadAsync(0, 50, _token);
        await _mail.ToggleConversationAsync(rows[1].RowId);
        late.SetResult(_repository.Thread(rows[1].RowId));
        await Task.Yield();
        Assert.False(_mail.IsConversationOpen(rows[1].RowId));
        _repository.LateThread = null;
        await _mail.ToggleConversationAsync(rows[1].RowId);
        Assert.True(_mail.IsConversationOpen(rows[1].RowId));

        // One message is left, so there is nothing to open any more.
        _repository.Thread = id => new(id, [rows[1].Message]);
        _mail.NoteMessagesChanged(null);
        await _mail.ReadAsync(0, 50, _token);
        Assert.False(_mail.IsConversationOpen(rows[1].RowId));
        Assert.Equal(7, (await _mail.ReadAsync(0, 50, _token)).Total);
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

        public void Visit(string address) => Destination = address;

        public void Reload() => Destination = "reload";
    }

    private sealed class RefusingSettingsRepository(ApiException refusal) : ISettingsRepository
    {
        public Task<SettingsDocument> GetAsync(CancellationToken cancellationToken) => Task.FromException<SettingsDocument>(refusal);

        public Task<SettingsDocument> SaveAsync(ViewSettingsPatch patch, CancellationToken cancellationToken) =>
            Task.FromException<SettingsDocument>(refusal);
    }

    [Theory]
    [InlineData("ready", "ready")]
    [InlineData("running", "running")]
    [InlineData(null, "failed")]
    public async Task Before_a_folder_is_saved_the_server_says_whether_it_can_be(string? answer, string expected)
    {
        using var session = new ClientSession(new FakeNavigator());
        Assert.Equal(expected, await new MailService(new FakeMailRepository { ExportState = answer }, session, TimeProvider.System).CheckExportAsync(Guid.CreateVersion7()));
    }

    internal sealed class FakeMailRepository : IMailRepository
    {
        public Func<Guid, MailboxStorage> Storage { get; set; } = _ => throw new NotSupportedException();

        public Task<MailboxStorage> GetStorageAsync(Guid accountId, CancellationToken cancellationToken) => Task.FromResult(Storage(accountId));

        public FakeMailRepository() => Query = query => Task.FromResult(Window(query, 1, "row"));

        public Func<MessageQuery, Task<MessageWindow>> Query { get; set; }
        public IReadOnlyList<MessageGroup>? Groups { get; set; }
        public MessageBatchResponse Answer { get; set; } = new(0, []);

        /// <summary>Why the server does not carry out an action. Null if it does.</summary>
        public ApiException? Refusal { get; set; }

        /// <summary>Answers instead of <see cref="Answer"/>.</summary>
        public Func<MessageBatchResponse>? Next { get; set; }
        public Func<Guid, ThreadResponse>? Thread { get; set; }
        public Task<ThreadResponse>? LateThread { get; set; }
        public MessageQuery? LastQuery { get; private set; }
        public MessageBatchRequest? LastBatch { get; private set; }
        public int QueryCount { get; private set; }
        public IReadOnlyList<FolderSummary> FolderList { get; set; } = [];
        public FolderArrangeRequest? Arranged { get; private set; }
        public List<MessageBatchRequest> Batches { get; } = [];

        public static MessageWindow Window(MessageQuery query, int total, string subject, IReadOnlyList<MessageGroup>? groups = null) => new("state", total, query.Position, false,
            [.. Enumerable.Range(query.Position, Math.Max(0, Math.Min(query.Limit, total - query.Position))).Select(position => new MessageRow(
                new(position + 1, 0, 0, new byte[8]), Message(total == 1 ? subject : $"{subject} {position}")))], groups, IsComplete: true);

        public Task<MessageWindow> QueryAsync(MessageQuery query, CancellationToken cancellationToken)
        {
            QueryCount++;
            return Query(LastQuery = query);
        }

        public Func<IReadOnlyList<MessageCountQuery>, IReadOnlyList<int?>> Count { get; set; } = lists => [.. lists.Select(_ => (int?)0)];
        public List<IReadOnlyList<MessageCountQuery>> Counted { get; } = [];

        public Task<IReadOnlyList<int?>> CountAsync(IReadOnlyList<MessageCountQuery> lists, CancellationToken cancellationToken)
        {
            Counted.Add(lists);
            return Task.FromResult(Count(lists));
        }

        public Task<MessageBatchResponse> ApplyAsync(MessageBatchRequest request, CancellationToken cancellationToken)
        {
            LastBatch = request;
            Batches.Add(request);
            return Refusal is null ? Task.FromResult(Next?.Invoke() ?? Answer) : Task.FromException<MessageBatchResponse>(Refusal);
        }

        public Task<IReadOnlyList<FolderSummary>> ListFoldersAsync(CancellationToken cancellationToken) => Task.FromResult(FolderList);

        public Task ArrangeFoldersAsync(FolderArrangeRequest request, CancellationToken cancellationToken)
        {
            Arranged = request;
            return Refusal is null ? Task.CompletedTask : Task.FromException(Refusal);
        }

        public Task<FolderSummary> CreateFolderAsync(FolderCreateRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<FolderSummary> ChangeFolderAsync(Guid id, FolderChangeRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task DeleteFolderAsync(Guid id, Guid? parentId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<ImportResponse> ImportAsync(Guid folderId, byte[] file, int start, CancellationToken cancellationToken) => throw new NotSupportedException();
        public string GetExportAddress(Guid folderId) => $"{folderId}";

        public string? ExportState { get; set; }

        public Task<FolderExportCheck> CheckExportAsync(Guid folderId, CancellationToken cancellationToken) =>
            ExportState is { } state ? Task.FromResult(new FolderExportCheck(state)) : Task.FromException<FolderExportCheck>(new HttpRequestException("Gone"));
        public Task EmptyFolderAsync(Guid id, CancellationToken cancellationToken) => throw new NotSupportedException();
        public FolderActionResponse Marked { get; set; } = new(0);
        public List<(Guid Folder, Guid Undo)> Undone { get; } = [];
        public Task<FolderActionResponse> MarkFolderReadAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult(Marked);

        public Task UndoMarkFolderReadAsync(Guid id, Guid undoId, CancellationToken cancellationToken)
        {
            Undone.Add((id, undoId));
            return Task.CompletedTask;
        }

        public Task SynchroniseAsync(Guid accountId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<MessageSummary>> ListAsync(IReadOnlyList<Guid> ids, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Func<Guid, MessageDetail> Detail { get; set; } = _ => throw new NotSupportedException();

        public Task<MessageDetail> GetAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult(Detail(id));
        public Func<Guid, MessageBody> Body { get; set; } = _ => throw new NotSupportedException();

        public Task<MessageBody> GetBodyAsync(Guid id, bool showRemote, bool asText, CancellationToken cancellationToken) => Task.FromResult(Body(id));
        public Task<MessageHeaders> GetHeadersAsync(Guid id, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<AttachmentText> GetAttachmentTextAsync(Guid id, string partId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<AttachedContacts> GetAttachedContactsAsync(Guid id, string partId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<AttachedMessage> GetAttachedMessageAsync(Guid id, string partId, bool showRemote, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<byte[]> GetAttachmentAsync(Guid id, string partId, CancellationToken cancellationToken) => throw new NotSupportedException();

        /// <summary>Answers to requests for a receipt, and whether the server takes them.</summary>
        public List<bool> Receipts { get; } = [];
        public bool RefusesReceipts { get; set; }

        public Task AnswerReceiptAsync(Guid id, ReceiptAnswer answer, CancellationToken cancellationToken)
        {
            Receipts.Add(answer.Send);
            return RefusesReceipts ? Task.FromException(new HttpRequestException("offline")) : Task.CompletedTask;
        }

        public Task TrustSenderAsync(string address, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<Category>> ListCategoriesAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<Category>> ReplaceCategoriesAsync(IReadOnlyList<Category> categories, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task UnsubscribeAsync(Guid id, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<string>> ListTrustedSendersAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task DistrustSenderAsync(string address, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task DistrustAllAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<ThreadResponse> GetThreadAsync(Guid id, CancellationToken cancellationToken) => LateThread ?? Task.FromResult(Thread!(id));

        private static MessageSummary Message(string subject) => new(Guid.CreateVersion7(), Guid.Empty, Guid.Empty, Guid.Empty, "mail", subject, null, [], 0,
            DateTimeOffset.UnixEpoch, null, 1, "", false, false, false, false, false, false, "normal", false, false, []);
    }
}
