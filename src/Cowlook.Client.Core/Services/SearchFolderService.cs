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
    private Dictionary<(Guid, string?), int> _counts = [];
    private IReadOnlyList<Counted> _counted = [];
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

    public int CountUnread(Guid searchId) => _counts.GetValueOrDefault((searchId, null));

    public int CountUnread(string keyword) => _counts.GetValueOrDefault((Guid.Empty, keyword));

    /// <summary>A category is a search for it in all folders. Names do not matter here.</summary>
    private IReadOnlyList<Counted> Wanted =>
    [
        .. _settings.SavedSearches.Select(search => new Counted(search.Id, null, search with { Name = "" })),
        .. _settings.FavouriteCategories.Select(keyword => new Counted(Guid.Empty, keyword, new(Guid.Empty, "", SearchParser.Write(new(Category: keyword), isGerman: false))))
    ];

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
        _counted = Wanted;
        var questions = _counted.Select(entry => (Key: (entry.Id, entry.Category), Query: ToQuery(entry.Search))).Where(entry => entry.Query is not null).ToArray();
        if (questions.Length == 0)
        {
            Show([]);
            return;
        }

        try
        {
            var counts = new Dictionary<(Guid, string?), int>();
            foreach (var part in questions.Chunk(MessageCountRequest.MaxLists))
            {
                foreach (var (question, count) in part.Zip(await _repository.CountAsync([.. part.Select(entry => entry.Query!)], _session.Lifetime)).Where(entry => entry.Second is > 0))
                {
                    counts[question.Key] = count!.Value;
                }
            }

            Show(counts);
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

    private void Show(Dictionary<(Guid, string?), int> counts)
    {
        if (_counts.Count != counts.Count || _counts.Except(counts).Any())
        {
            _counts = counts;
            Changed?.Invoke();
        }
    }

    private void Follow(ChangeEvent change)
    {
        if (change.Type is StateTypes.Message or StateTypes.Folder && _settings.SavedSearches.Count + _settings.FavouriteCategories.Count > 0)
        {
            _ = RefreshAsync();
        }
    }

    private void Compare()
    {
        if (!_counted.ToHashSet().SetEquals(Wanted))
        {
            _ = RefreshAsync();
        }
    }

    private void Clear() => (_counts, _counted) = ([], []);

    private sealed record Counted(Guid Id, string? Category, SavedSearch Search);
}
