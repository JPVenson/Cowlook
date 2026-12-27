using Cowlook.Contracts;

namespace Cowlook.Client.Core;

public sealed partial class MailStore
{
    private string _search = "";
    private string _filter = "all";

    public bool IsApplyingAction { get; private set; }
    public bool CanUndo => _undo is not null;
    private string? _undo;
    private Guid _undoFolderId;

    public async Task ApplyActionAsync(IReadOnlyList<Guid> ids, string action)
    {
        if (!IsReady || IsApplyingAction || ids.Count == 0)
        {
            return;
        }

        IsApplyingAction = true;
        HasWriteError = false;
        var token = _lifetime.Token;
        var principal = _principal;
        try
        {
            var request = new DemoMessageAction(SelectedFolderId, ids.ToArray(), action);
            var result = await repository.ApplyActionAsync(principal, request, token);
            if (token.IsCancellationRequested || principal != _principal)
            {
                return;
            }

            _undo = result.UndoToken;
            _undoFolderId = SelectedFolderId;

            // A user may have navigated or typed a new query while the write was pending.
            await SearchAsync(_search, _filter);
            if (!token.IsCancellationRequested && principal == _principal)
            {
                var folders = await repository.GetFoldersAsync(principal, token);
                if (!token.IsCancellationRequested && principal == _principal)
                {
                    Folders = folders.Items;
                }
            }
        }
        catch (Exception ex) when (IsRequestFailure(ex))
        {
            if (!token.IsCancellationRequested)
            {
                HasWriteError = true;
                CheckSession(ex);
            }
        }
        finally
        {
            IsApplyingAction = false;
        }
    }

    public async Task UndoLastActionAsync()
    {
        if (!IsReady || IsApplyingAction || _undo is null)
        {
            return;
        }

        IsApplyingAction = true;
        HasWriteError = false;
        var token = _lifetime.Token;
        var principal = _principal;
        var undo = _undo;
        try
        {
            await repository.UndoActionAsync(principal, new(_undoFolderId, undo), token);
            if (token.IsCancellationRequested || principal != _principal)
            {
                return;
            }

            _undo = null;
            await SearchAsync(_search, _filter);
            if (!token.IsCancellationRequested && principal == _principal)
            {
                Folders = (await repository.GetFoldersAsync(principal, token)).Items;
            }
        }
        catch (Exception ex) when (IsRequestFailure(ex))
        {
            if (!token.IsCancellationRequested)
            {
                HasWriteError = true;
                CheckSession(ex);
            }
        }
        finally
        {
            IsApplyingAction = false;
        }
    }
}
