using Cowlook.Client.Core.Repositories;
using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <summary>One instance per tab. Only the answer to the latest query may change the list.</summary>
public sealed class MailService : IMailService
{
    private readonly IMailRepository _repository;
    private readonly ClientSession _session;
    private CancellationTokenSource? _query;
    private string _search = "";
    private string _filter = "all";
    private DemoUndoAction? _undo;

    public MailService(IMailRepository repository, ClientSession session)
    {
        _repository = repository;
        _session = session;
        session.Ended += Clear;
    }

    public IReadOnlyList<FolderSummary> Folders { get; private set; } = [];
    public IReadOnlyList<DemoMessage> Messages { get; private set; } = [];
    public Guid SelectedFolderId { get; private set; }
    public bool IsLoading => _query is not null;
    public bool IsApplyingAction { get; private set; }
    public bool HasReadError { get; private set; }
    public bool HasWriteError { get; private set; }
    public bool CanUndo => _undo is not null;

    public Task OpenAsync(IReadOnlyList<FolderSummary> folders)
    {
        Folders = folders;
        HasReadError = false;
        if (folders.Count == 0)
        {
            return Task.CompletedTask;
        }

        var first = folders.FirstOrDefault(folder => folder.Role == "inbox") ?? folders[0];
        return SelectFolderAsync(first.Id);
    }

    public Task SelectFolderAsync(Guid folderId)
    {
        SelectedFolderId = folderId;
        return SearchAsync("", "all");
    }

    public async Task SearchAsync(string search, string filter)
    {
        (_search, _filter) = (search, filter);
        _query?.Cancel();
        using var current = CancellationTokenSource.CreateLinkedTokenSource(_session.Lifetime);
        _query = current;
        Messages = [];
        HasReadError = false;
        try
        {
            var window = await _repository.QueryAsync(new(SelectedFolderId, search, filter), current.Token);
            if (!current.IsCancellationRequested)
            {
                Messages = window.Items;
            }
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            if (!current.IsCancellationRequested)
            {
                HasReadError = true;
                _session.EndIfRefused(exception);
            }
        }
        finally
        {
            if (_query == current)
            {
                _query = null;
            }
        }
    }

    public Task ApplyActionAsync(IReadOnlyList<Guid> messageIds, string action)
    {
        var folderId = SelectedFolderId;
        return messageIds.Count == 0 ? Task.CompletedTask : WriteAsync(async () =>
        {
            var result = await _repository.ApplyAsync(new(folderId, messageIds, action), _session.Lifetime);
            _undo = result.UndoToken is { } token ? new(folderId, token) : null;
        });
    }

    public Task UndoLastActionAsync()
    {
        return _undo is not { } undo ? Task.CompletedTask : WriteAsync(async () =>
        {
            await _repository.UndoAsync(undo, _session.Lifetime);
            _undo = null;
        });
    }

    /// <summary>Runs one write at a time and then shows what the server made of it.</summary>
    private async Task WriteAsync(Func<Task> write)
    {
        if (IsApplyingAction || _session.PrincipalId is null)
        {
            return;
        }

        IsApplyingAction = true;
        HasWriteError = false;
        try
        {
            await write();

            // The user may have opened another folder or typed a new search meanwhile, so repeat the latest query.
            await SearchAsync(_search, _filter);
            var folders = await _repository.GetFoldersAsync(_session.Lifetime);
            if (!_session.Lifetime.IsCancellationRequested)
            {
                Folders = folders.Items;
            }
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            if (!_session.Lifetime.IsCancellationRequested)
            {
                HasWriteError = true;
                _session.EndIfRefused(exception);
            }
        }
        finally
        {
            IsApplyingAction = false;
        }
    }

    private void Clear()
    {
        Folders = [];
        Messages = [];
        SelectedFolderId = Guid.Empty;
        _undo = null;
    }
}
