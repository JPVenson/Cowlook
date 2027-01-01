using Cowlook.Client.Core.Repositories;
using Cowlook.Client.Core.Services;
using Cowlook.Contracts;
using Xunit;

namespace Cowlook.Tests;

/// <summary>The numbers beside the search folders, without a server.</summary>
public sealed class SearchFolderTests : IDisposable
{
    private static readonly SavedSearch _invoices = new(Guid.CreateVersion7(), "Invoices", "subject:invoice"), _read = new(Guid.CreateVersion7(), "Read", "is:read from:dana");
    private readonly FakeTab _tab = new();
    private readonly ClientServiceTests.FakeMailRepository _repository = new();
    private readonly ClientSession _session;
    private readonly MailService _mail;
    private readonly SettingsService _settings;
    private readonly SearchFolderService _folders;

    public SearchFolderTests()
    {
        _session = new(_tab);
        _mail = new(_repository, _session, TimeProvider.System);
        _settings = new(new SilentSettingsRepository(), _session);
        _folders = new(_repository, _mail, _settings, _tab, _session, new HurriedClock());
    }

    public void Dispose() => _session.Dispose();

    [Fact]
    public Task Unread_messages_are_counted_in_one_question_and_only_where_there_can_be_some() => OneThread.RunAsync(async () =>
    {
        var folders = await OpenMailAsync("inbox", "junk", null);
        var project = new SavedSearch(Guid.CreateVersion7(), "Project", "before:2026-01-01", folders[2].Id);
        var gone = new SavedSearch(Guid.CreateVersion7(), "Gone", "is:flagged", Guid.CreateVersion7());
        Save([_invoices, _read, project, gone]);
        _repository.Count = _ => [7, 0, null];
        await _folders.RefreshAsync();

        var asked = _repository.Counted[^1];
        Assert.Equal([folders[0].Id, folders[2].Id], asked[0].Scope.FolderIds!);
        Assert.Equal((true, "invoice"), (asked[0].Filter!.IsUnread, asked[0].Filter!.Subject));
        Assert.Equal([folders[2].Id], asked[1].Scope.FolderIds!);

        // The folder of the last one does not exist any more, so it looks everywhere, as it does when somebody opens it.
        Assert.Equal((3, 2), (asked.Count, asked[2].Scope.FolderIds!.Count));
        Assert.Equal((7, 0, 0, 0), (_folders.CountUnread(_invoices.Id), _folders.CountUnread(_read.Id), _folders.CountUnread(project.Id), _folders.CountUnread(gone.Id)));
    });

    [Fact]
    public async Task Changes_count_again_and_another_name_does_not()
    {
        await OpenMailAsync("inbox");
        _tab.Raise(StateTypes.Message);
        Assert.Empty(_repository.Counted);

        _repository.Count = _ => [2];
        Save([_invoices]);
        await _folders.RefreshAsync();
        var before = _repository.Counted.Count;
        Save([_invoices with { Name = "Bills" }]);
        _tab.Raise(StateTypes.Draft);
        Assert.Equal((before, 2), (_repository.Counted.Count, _folders.CountUnread(_invoices.Id)));

        var changes = 0;
        _folders.Changed += () => changes++;
        _repository.Count = _ => [1];
        _tab.Raise(StateTypes.Message);
        await _folders.RefreshAsync();
        Assert.Equal((1, 1), (_folders.CountUnread(_invoices.Id), changes));
    }

    [Fact]
    public async Task A_favourite_category_is_counted_in_all_folders_and_again_when_it_is_new()
    {
        var folders = await OpenMailAsync("inbox", "trash", null);
        _repository.Count = lists => [.. Enumerable.Range(5, lists.Count)];
        Save([_invoices]);
        _ = _settings.ToggleFavouriteCategoryAsync("$label1");
        await _folders.RefreshAsync();

        var asked = _repository.Counted[^1];
        Assert.Equal([folders[0].Id, folders[2].Id], asked[1].Scope.FolderIds!);
        Assert.Equal(("$label1", true), (asked[1].Filter!.Category, asked[1].Filter!.IsUnread));
        Assert.Equal((5, 6, 0), (_folders.CountUnread(_invoices.Id), _folders.CountUnread("$label1"), _folders.CountUnread("work")));
    }

    [Fact]
    public async Task More_lists_than_one_question_may_have_are_asked_in_parts()
    {
        await OpenMailAsync("inbox");
        _repository.Count = lists => [.. Enumerable.Repeat(1, lists.Count)];
        Save([.. Enumerable.Range(0, SavedSearch.MaxCount).Select(number => new SavedSearch(Guid.CreateVersion7(), $"{number}", $"subject:{number}"))]);
        _ = _settings.SetFavouriteCategoriesAsync(["work", "home"]);
        await _folders.RefreshAsync();
        Assert.Equal([MessageCountRequest.MaxLists, 2], _repository.Counted.TakeLast(2).Select(lists => lists.Count));
        Assert.Equal((1, 1), (_folders.CountUnread(_settings.SavedSearches[^1].Id), _folders.CountUnread("home")));
    }

    [Fact]
    public async Task What_cannot_be_counted_keeps_its_number()
    {
        await OpenMailAsync("inbox");
        _repository.Count = _ => [2];
        Save([_invoices]);
        await _folders.RefreshAsync();
        _repository.Count = _ => throw new HttpRequestException("Gone for a moment.");
        await _folders.RefreshAsync();
        Assert.Equal(2, _folders.CountUnread(_invoices.Id));
    }

    /// <summary>The value counts at once, and nobody waits for the server.</summary>
    private void Save(IReadOnlyList<SavedSearch> searches) => _ = _settings.SetSavedSearchesAsync(searches);

    private async Task<FolderSummary[]> OpenMailAsync(params string?[] roles)
    {
        FolderSummary[] folders = [.. roles.Select(role => new FolderSummary(Guid.CreateVersion7(), Guid.Empty, role ?? "Projects", null, role, 0, 0))];
        await _mail.OpenAsync(folders);
        return folders;
    }

    /// <summary>Never answers, so what somebody has set stays as it was set.</summary>
    private sealed class SilentSettingsRepository : ISettingsRepository
    {
        public Task<SettingsDocument> GetAsync(CancellationToken cancellationToken) => new TaskCompletionSource<SettingsDocument>().Task;

        public Task<SettingsDocument> SaveAsync(ViewSettingsPatch patch, CancellationToken cancellationToken) => new TaskCompletionSource<SettingsDocument>().Task;
    }
}
