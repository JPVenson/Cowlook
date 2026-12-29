using Cowlook.Client.Core.Repositories;
using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <remarks>Every search is a question to the database, so many changes in a row are counted once.</remarks>
public sealed class SearchFolderService : ISearchFolderService
{
    private static readonly TimeSpan Pause = TimeSpan.FromSeconds(2);

    private readonly IMailRepository _repository;
    private readonly IMailService _mail;
    private readonly ISettingsService _settings;
    private readonly ClientSession _session;
    private readonly TimeProvider _clock;
    private Dictionary<Guid, int> _counts = [];
    private IReadOnlyList<SavedSearch> _counted = [];
    private Task _refreshing = Task.CompletedTask;
    private bool _isRunning, _again;

    public SearchFolderService(IMailRepository repository, IMailService mail, ISettingsService settings, ILiveService live, ClientSession session, TimeProvider clock)
    {
        (_repository, _mail, _settings, _session, _clock) = (repository, mail, settings, session, clock);
        live.ChangeReceived += Follow;
        settings.Changed += Compare;
        session.Ended += Clear;
    }

    public event Action? Changed;

    public int CountUnread(Guid searchId) => _counts.GetValueOrDefault(searchId);

    public Task RefreshAsync()
    {
        _again = true;
        return _isRunning ? _refreshing : _refreshing = RunAsync();
    }

    private async Task RunAsync()
    {
        _isRunning = true;
        try
        {
            while (_again)
            {
                _again = false;
                await CountAsync();
                await Task.Delay(Pause, _clock, _session.Lifetime);
            }
        }
        catch (OperationCanceledException)
        {
            // The session has ended.
        }
        finally
        {
            _isRunning = false;
        }
    }

    private async Task CountAsync()
    {
        var searches = _counted = _settings.SavedSearches;
        var questions = searches.Select(search => (search.Id, Query: ToQuery(search))).Where(entry => entry.Query is not null).ToArray();
        if (questions.Length == 0)
        {
            Show([]);
            return;
        }

        try
        {
            var counts = await _repository.CountAsync([.. questions.Select(entry => entry.Query!)], _session.Lifetime);
            Show(questions.Zip(counts).Where(entry => entry.Second is > 0).ToDictionary(entry => entry.First.Id, entry => entry.Second!.Value));
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            // The old numbers are still better than none. The next change counts again.
            _session.EndIfRefused(exception);
        }
    }

    /// <returns>Null if the search never shows an unread message, or if there is no folder yet.</returns>
    private MessageCountQuery? ToQuery(SavedSearch search)
    {
        var filter = new ListView(search.Search).ToFilter() ?? new();
        var folders = _mail.Folders.Any(folder => folder.Id == search.FolderId) ? search.WithSubfolders ? FolderOrder.Within(_mail.Folders, search.FolderId!.Value) : [search.FolderId!.Value] : _mail.SearchedFolders;
        return filter.IsUnread == false || folders.Count == 0 ? null : new(new(folders), filter with { IsUnread = true, IsInBody = false });
    }

    private void Show(Dictionary<Guid, int> counts)
    {
        if (_counts.Count != counts.Count || _counts.Except(counts).Any())
        {
            _counts = counts;
            Changed?.Invoke();
        }
    }

    private void Follow(ChangeEvent change)
    {
        if (change.Type is StateTypes.Message or StateTypes.Folder && _settings.SavedSearches.Count > 0)
        {
            _ = RefreshAsync();
        }
    }

    private void Compare()
    {
        if (!_counted.Select(search => search with { Name = "" }).ToHashSet().SetEquals(_settings.SavedSearches.Select(search => search with { Name = "" })))
        {
            _ = RefreshAsync();
        }
    }

    private void Clear() => (_counts, _counted) = ([], []);
}
