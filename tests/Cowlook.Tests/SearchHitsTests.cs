using Cowlook.Client.Core.Services;
using Cowlook.Contracts;
using Xunit;

namespace Cowlook.Tests;

/// <summary>Where a list looks, and which words are marked in it.</summary>
public sealed class SearchHitsTests
{
    [Theory]
    [InlineData("Harbour project", "harbour", "[Harbour] project")]
    [InlineData("Grüße an Müller", "muller gruße", "[Grüße] an [Müller]")]
    [InlineData("aaa", "aa", "[aa]a")]
    [InlineData("invoice invoices", "invoice invoices", "[invoice] [invoices]")]
    [InlineData("<b>Tea</b>", "tea", "<b>[Tea]</b>")]
    [InlineData("", "tea", "")]
    [InlineData("No hit", "tea", "No hit")]
    public void Words_are_marked_as_the_server_finds_them(string line, string words, string expected) =>
        Assert.Equal(expected, string.Concat(SearchHits.Split(line, words.Split(' ')).Select(piece => piece.IsHit ? $"[{piece.Text}]" : piece.Text)));

    [Fact]
    public void Conditions_give_their_words_and_a_folder_gives_none()
    {
        Assert.Equal(["harbour", "plan", "ben"], SearchHits.WordsOf(new("from:ben subject:plan harbour a is:unread HARBOUR")));
        Assert.Empty(SearchHits.WordsOf(new()));
    }

    [Fact]
    public async Task A_list_can_cover_subfolders_or_every_inbox()
    {
        using var session = new ClientSession(new FakeTab());
        var repository = new ClientServiceTests.FakeMailRepository();
        var mail = new MailService(repository, session, TimeProvider.System);
        var (own, other) = (Guid.CreateVersion7(), Guid.CreateVersion7());
        FolderSummary[] folders =
        [
            Folder(own, "inbox"), Folder(own, "sent"), Folder(own, null), Folder(other, "inbox")
        ];
        var (projects, below) = (folders[2], Folder(own, null) with { ParentId = folders[2].Id });
        await mail.OpenAsync([.. folders, below, Folder(own, null) with { ParentId = below.Id, IsSelectable = false }]);

        await mail.ShowAsync(new("plan", IsEverywhere: false, WithSubfolders: true), projects.Id);
        Assert.Equal(([projects.Id, below.Id], true), (Asked(), mail.IsAcrossFolders), new ScopeComparer());
        await mail.ShowAsync(mail.View with { Search = "" });
        Assert.Equal(([projects.Id], false), (Asked(), mail.IsAcrossFolders), new ScopeComparer());

        await mail.ShowAsync(new(IsAllInboxes: true), folders[0].Id);
        Assert.Equal(([folders[0].Id, folders[3].Id], true), (Asked(), mail.IsAcrossFolders), new ScopeComparer());
        Assert.False(repository.LastQuery!.CollapseThreads);
        await mail.ShowAsync(mail.View with { Search = "plan", IsEverywhere = false });
        Assert.Equal(([folders[0].Id, folders[3].Id], true), (Asked(), mail.IsAcrossFolders), new ScopeComparer());
        await mail.ShowAsync(mail.View with { IsEverywhere = true });
        Assert.Equal(5, Asked().Count);

        IReadOnlyList<Guid> Asked() => repository.LastQuery!.Scope.FolderIds!;
    }

    private static FolderSummary Folder(Guid account, string? role) => new(Guid.CreateVersion7(), account, role ?? "Projects", null, role, 0, 0);

    private sealed class ScopeComparer : IEqualityComparer<(IReadOnlyList<Guid> Folders, bool IsAcross)>
    {
        public bool Equals((IReadOnlyList<Guid> Folders, bool IsAcross) x, (IReadOnlyList<Guid> Folders, bool IsAcross) y) => x.Folders.SequenceEqual(y.Folders) && x.IsAcross == y.IsAcross;

        public int GetHashCode((IReadOnlyList<Guid> Folders, bool IsAcross) value) => value.Folders.Count;
    }
}
