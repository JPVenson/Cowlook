using Cowlook.Client.Core.Repositories;
using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

public sealed class FlaggedMailService : IFlaggedMailService
{
    /// <summary>The API takes no more folders in one question, and gives no more rows in one answer.</summary>
    private const int MostFolders = 200, LongestPage = 200;
    private const int FirstRows = 100;

    private readonly IMailRepository _repository;
    private readonly IMailService _mail;
    private readonly ClientSession _session;
    private readonly Dictionary<Guid, MessageSummary> _done = [];
    private readonly HashSet<Guid> _writing = [];
    private IReadOnlyList<MessageSummary> _rows = [];
    private int _total, _wanted = FirstRows;
    private Task _refreshing = Task.CompletedTask;
    private bool _isOpen, _isReading, _again;

    public FlaggedMailService(IMailRepository repository, IMailService mail, ILiveService live, ClientSession session)
    {
        (_repository, _mail, _session) = (repository, mail, session);
        live.ChangeReceived += Follow;
        session.Ended += Clear;
    }

    public event Action? Changed;

    public bool IsShown { get; set; }
    public IReadOnlyList<MessageSummary> Messages => [.. _rows.Where(row => !_done.ContainsKey(row.Id))];
    public IReadOnlyList<MessageSummary> Done => [.. _done.Values.OrderByDescending(message => message.ReceivedAt)];
    public int Total => _total - _rows.Count(row => _done.ContainsKey(row.Id));
    public bool HasMore => _rows.Count < _total;
    public bool IsLoaded { get; private set; }
    public bool HasReadError { get; private set; }
    public bool HasWriteError { get; private set; }

    public Task OpenAsync()
    {
        _isOpen = true;
        return RefreshAsync();
    }

    public void Leave()
    {
        // Whatever was done stays done. The next time only what still has a flag is shown.
        _isOpen = false;
        _done.Clear();
    }

    public Task ReadMoreAsync()
    {
        _wanted += LongestPage;
        return RefreshAsync();
    }

    public Task RefreshAsync()
    {
        // Whoever asks while an answer is on its way wants a newer one.
        _again = true;
        return _isReading ? _refreshing : _refreshing = ReadAsync();

        async Task ReadAsync()
        {
            _isReading = true;
            while (_again)
            {
                _again = false;
                await LoadAsync();
            }

            _isReading = false;
        }
    }

    public void ForgetError()
    {
        HasWriteError = false;
        Changed?.Invoke();
    }

    public async Task SetFlaggedAsync(MessageSummary message, bool isFlagged)
    {
        if (!_writing.Add(message.Id))
        {
            // One change at a time for each message. The row shows what the first one makes of it.
            return;
        }

        Show(isFlagged);
        HasWriteError = false;
        Changed?.Invoke();
        try
        {
            await _repository.ApplyAsync(new(new(MessageIds: [message.Id], SourceFolderId: message.FolderId), new("setFlagged", isFlagged)), _session.Lifetime);
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            _session.EndIfRefused(exception);
            HasWriteError = !_session.Lifetime.IsCancellationRequested;
            Show(!isFlagged);
        }
        finally
        {
            _writing.Remove(message.Id);
        }

        await RefreshAsync();

        void Show(bool hasFlag)
        {
            if (!hasFlag)
            {
                _done[message.Id] = message;
            }
            else if (_done.Remove(message.Id) && _rows.All(row => row.Id != message.Id))
            {
                (_rows, _total) = ([.. _rows.Append(message).OrderByDescending(row => row.ReceivedAt)], _total + 1);
            }
        }
    }

    private void Follow(ChangeEvent change)
    {
        if (_isOpen && change.Type is StateTypes.Message or StateTypes.Folder)
        {
            _ = RefreshAsync();
        }
    }

    private async Task LoadAsync()
    {
        var writing = _writing.ToHashSet();
        Guid[] folders = [.. _mail.Folders.Where(folder => folder.IsSelectable && folder.Role is not ("junk" or "trash")).Select(folder => folder.Id).Take(MostFolders)];
        if (folders.Length == 0)
        {
            // Right after the first sign-in no folder is known yet. The stream tells when that changes.
            return;
        }

        try
        {
            var rows = new List<MessageSummary>();
            MessageWindow window;
            do
            {
                window = await _repository.QueryAsync(new(new(folders), new(IsFlagged: true), new("receivedAt", true), Position: rows.Count, Limit: Math.Min(LongestPage, _wanted - rows.Count)), _session.Lifetime);
                rows.AddRange(window.Items.Select(row => row.Message));
            }
            while (rows.Count < _wanted && rows.Count < window.Total && window.Items.Count > 0);

            // Two pages of a list that changes in between can overlap.
            (_rows, _total, IsLoaded, HasReadError) = ([.. rows.DistinctBy(row => row.Id)], window.Total, true, false);

            // Somebody has flagged it once more elsewhere. A change that was on its way when this was asked says nothing about that.
            foreach (var row in _rows.Where(row => !writing.Contains(row.Id) && !_writing.Contains(row.Id)))
            {
                _done.Remove(row.Id);
            }
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            _session.EndIfRefused(exception);
            HasReadError = !_session.Lifetime.IsCancellationRequested;
        }

        Changed?.Invoke();
    }

    private void Clear()
    {
        (_isOpen, IsShown, IsLoaded, _rows, _total) = (false, false, false, [], 0);
        _done.Clear();
    }
}
