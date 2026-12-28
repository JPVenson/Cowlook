using System.Net;
using Cowlook.Client.Core.Repositories;
using Cowlook.Client.Core.Services;
using Cowlook.Contracts;
using Xunit;

namespace Cowlook.Tests;

public sealed class FolderOrderTests : IDisposable
{
    private static readonly Guid Account = Guid.CreateVersion7();
    private static readonly FolderSummary Inbox = Folder("Inbox", role: "inbox");
    private static readonly FolderSummary Ants = Folder("Ants");
    private static readonly FolderSummary Nest = Folder("Nest", Ants.Id);
    private static readonly FolderSummary Bees = Folder("Bees");
    private static readonly FolderSummary Hive = Folder("Hive", Ants.Id);
    private static readonly FolderSummary Cats = Folder("Cats");
    private static readonly FolderSummary Team = Folder("Team") with { IsShared = true };
    private static readonly IReadOnlyList<FolderSummary> All = [Inbox, Ants, Nest, Bees, Hive, Cats, Team];

    private readonly ClientServiceTests.FakeMailRepository _repository = new() { FolderList = All };
    private readonly ClientSession _session = new(new ClientServiceTests.FakeNavigator());
    private readonly MailService _mail;

    public FolderOrderTests()
    {
        _mail = new(_repository, _session, TimeProvider.System);
        _session.Begin(Guid.CreateVersion7());
    }

    public void Dispose() => _session.Dispose();

    [Fact]
    public void A_folder_moves_among_those_of_its_parent()
    {
        Assert.Equal(["Inbox", "Cats", "Nest", "Ants", "Hive", "Bees", "Team"], NamesOf(FolderOrder.Place(All, Cats.Id, 0)));
        Assert.Equal(["Inbox", "Bees", "Nest", "Ants", "Hive", "Cats", "Team"], NamesOf(FolderOrder.Place(All, Ants.Id, 1)));
        Assert.Equal(["Inbox", "Bees", "Nest", "Cats", "Hive", "Ants", "Team"], NamesOf(FolderOrder.Place(All, Ants.Id, 99)));
        Assert.Equal(["Inbox", "Ants", "Hive", "Bees", "Nest", "Cats", "Team"], NamesOf(FolderOrder.Place(All, Nest.Id, 1)));

        // All of the level have a place from then on, and nobody else.
        Assert.Equal(["Ants", "Bees", "Cats"], FolderOrder.Place(All, Cats.Id, 0)!.Where(folder => folder.IsPlaced).Select(folder => folder.Name).Order());
    }

    [Fact]
    public void What_cannot_move_stays()
    {
        Assert.Null(FolderOrder.Place(All, Ants.Id, 0));
        Assert.Null(FolderOrder.Place(All, Ants.Id, -1));
        Assert.Null(FolderOrder.Place(All, Inbox.Id, 2));
        Assert.Null(FolderOrder.Place(All, Team.Id, 0));
        Assert.Null(FolderOrder.Place(All, Guid.CreateVersion7(), 0));
        Assert.Null(FolderOrder.Place([Inbox, Ants], Ants.Id, 1));
    }

    [Fact]
    public async Task The_whole_level_is_sent()
    {
        await _mail.RefreshFoldersAsync();
        await _mail.PlaceFolderAsync(Cats.Id, 1);
        Assert.Equal([Ants.Id, Cats.Id, Bees.Id], _repository.Arranged!.FolderIds);
        Assert.False(_repository.Arranged.IsByName);

        await _mail.SortFoldersByNameAsync(Hive.Id);
        Assert.Equal([Nest.Id, Hive.Id], _repository.Arranged!.FolderIds);
        Assert.True(_repository.Arranged.IsByName);
        Assert.False(_mail.HasWriteError);
    }

    [Fact]
    public async Task The_new_order_shows_at_once_and_goes_if_it_was_refused()
    {
        await _mail.RefreshFoldersAsync();
        _repository.Refusal = new ApiException(HttpStatusCode.BadGateway, null);
        var seen = new List<string>();
        _mail.Changed += () => seen.Add(string.Join(" ", _mail.Folders.Where(folder => folder is { Role: null, ParentId: null, IsShared: false }).Select(folder => folder.Name)));
        await _mail.PlaceFolderAsync(Cats.Id, 0);
        Assert.Equal(("Cats Ants Bees", "Ants Bees Cats", true), (seen[0], seen[^1], _mail.HasWriteError));
    }

    private static string[] NamesOf(IReadOnlyList<FolderSummary>? folders) => [.. folders!.Select(folder => folder.Name)];

    private static FolderSummary Folder(string name, Guid? parent = null, string? role = null) => new(Guid.CreateVersion7(), Account, name, parent, role, 0, 0);
}
