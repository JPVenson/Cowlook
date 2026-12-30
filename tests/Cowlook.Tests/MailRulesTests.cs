using System.Globalization;
using Cowlook.Contracts;
using Cowlook.Core.Mail;
using Cowlook.Core.Repositories;
using Cowlook.Server.Services.Mail;
using Cowlook.Server.Services.Sync;
using Xunit;

namespace Cowlook.Tests;

/// <summary>The rules of the mail list that need no mail server.</summary>
public sealed class MailRulesTests
{
    [Theory]
    [InlineData("2026-12-31", "today"), InlineData("2026-12-30", "yesterday"), InlineData("2026-12-28", "thisWeek"), InlineData("2026-12-27", "lastWeek")]
    [InlineData("2026-12-21", "lastWeek"), InlineData("2026-12-20", "thisMonth"), InlineData("2026-12-01", "thisMonth"), InlineData("2026-11-30", "lastMonth")]
    [InlineData("2026-10-31", "month:2026-10"), InlineData("2027-01-02", "today")]
    public void A_day_belongs_to_one_group(string day, string expected) =>
        Assert.Equal(expected, DateGroups.KeyOf(DateOnly.Parse(day, CultureInfo.InvariantCulture), new(2026, 12, 31), DayOfWeek.Monday));

    [Fact]
    public void Groups_cover_the_list_without_gaps_and_follow_the_zone_of_the_reader()
    {
        var berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");
        MessagePlaceDto[] rows =
        [
            Place("2026-10-01T10:00:00Z", isPinned: true), Place("2026-12-27T08:00:00Z"), Place("2026-12-26T23:30:00Z"), Place("2026-12-26T22:30:00Z"), Place("2026-11-10T10:00:00Z")
        ];
        var groups = DateGroups.Create(rows, pinnedFirst: true, berlin, DayOfWeek.Monday, DateTimeOffset.Parse("2026-12-27T12:00:00Z", CultureInfo.InvariantCulture));
        Assert.Equal([new("pinned", 0, 1), new("today", 1, 2), new("yesterday", 3, 1), new MessageGroup("lastMonth", 4, 1)], groups);
    }

    [Fact]
    public void Other_orders_have_groups_of_their_own()
    {
        MessagePlaceDto[] senders = [Place("2026-12-27T08:00:00Z", isPinned: true) with { SortText = "Zoe" }, Place("2026-12-27T08:00:00Z") with { SortText = "Ann" }, Place("2026-12-26T08:00:00Z") with { SortText = "ANN " }, Place("2026-12-27T08:00:00Z") with { SortText = "" }];
        Assert.Equal([new("pinned", 0, 1), new("from:Ann", 1, 2), new MessageGroup("from:", 3, 1)], ValueGroups.Create(senders, new("from"))!);
        MessagePlaceDto[] sizes = [.. new[] { 9_000_000L, 2_000_000, 150_000, 30_000, 900, 100 }.Select(size => Place("2026-12-27T08:00:00Z") with { SortNumber = size })];
        Assert.Equal([new("size:huge", 0, 1), new("size:large", 1, 1), new("size:medium", 2, 1), new("size:small", 3, 1), new MessageGroup("size:tiny", 4, 2)], ValueGroups.Create(sizes, new("size"))!);
        Assert.Equal(["importance:high", "importance:normal", "importance:low"], ValueGroups.Create([.. new[] { 1L, 0, -1 }.Select(level => Place("2026-12-27T08:00:00Z") with { SortNumber = level })], new("importance"))!.Select(group => group.Key));
        Assert.Null(ValueGroups.Create(senders, new("subject")));
        Assert.Null(ValueGroups.Create([.. Enumerable.Range(0, 1500).Select(number => Place("2026-12-27T08:00:00Z") with { SortText = $"{number}" })], new("from")));
    }

    [Theory]
    [InlineData("Budget", "BUDGET"), InlineData("Re: AW: Fwd:  Budget", "BUDGET"), InlineData("[list] Re: Budget", "BUDGET"), InlineData("RE[2]: Budget", "BUDGET")]
    [InlineData("Regarding: Budget", "REGARDING: BUDGET"), InlineData("Re:", ""), InlineData(null, "")]
    public void The_base_subject_drops_what_programs_put_in_front(string? subject, string expected) => Assert.Equal(expected, ThreadKeys.BaseSubject(subject));

    [Fact]
    public void Folding_finds_words_without_case_and_accents()
    {
        Assert.Equal("strasse cafe naive", SearchText.Fold("Straße Café naïve"));
        Assert.Equal(["uber", "straße".Replace("ß", "ss")], SearchText.ToWords("  Über STRASSE uber "));
        Assert.Null(SearchText.ToWords("  "));
    }

    [Fact]
    public void Roles_go_to_the_folder_that_deserves_them_most()
    {
        var resolved = FolderRoleResolver.Resolve(
        [
            Folder("Zebra"), Folder("INBOX", FolderRoles.Inbox), Folder("Old/Sent", FolderRoles.Sent, "Old"), Folder("Sent", FolderRoles.Sent), Folder("Papierkorb"),
            Folder("Shared/bob/Drafts", isShared: true), Folder("Old"), Folder("alpha")
        ]);
        Assert.Equal(["INBOX", "Sent", "Papierkorb", "alpha", "Old", "Old/Sent", "Zebra", "Shared/bob/Drafts"], resolved.Select(folder => folder.Path));
        Assert.Equal(["inbox", "sent", "trash", null, null, null, null, null], resolved.Select(folder => folder.Role));
    }

    [Fact]
    public void Servers_that_do_not_say_what_a_folder_is_for_are_understood_by_its_name()
    {
        // As a mailbox looks that several programs have used, in the language of each. The first of two names for the same is not chosen by chance.
        Assert.Equal(["Gesendete Objekte sent", "Brouillons drafts", "Corbeille trash", "Courrier indesirable junk", "ARCHIVES archive"],
            RolesOf(Folder("Envoyés"), Folder("Gesendete Objekte"), Folder("Brouillons"), Folder("Corbeille"), Folder("Courrier indesirable"), Folder("ARCHIVES"), Folder("Rechnungen")));
        Assert.Equal(["Отправленные sent", "Корзина trash", "迷惑メール junk"], RolesOf(Folder("Отправленные"), Folder("Корзина"), Folder("迷惑メール"), Folder("Kunden/Kopie robocze", parent: "Kunden")));

        // Some servers keep everything below the inbox. A folder further down belongs to the person.
        Assert.Equal(["INBOX/Sent sent", "INBOX/Papierkorb trash"],
            RolesOf(Folder("INBOX/Sent", parent: "INBOX"), Folder("INBOX/Papierkorb", parent: "INBOX"), Folder("INBOX/Projekt/Archiv", parent: "INBOX/Projekt")));
        Assert.Equal(["Gelöscht trash"], RolesOf(Folder("INBOX/Trash", parent: "INBOX"), Folder("Gelöscht")));

        // What the server says counts more than any name, and the name of the folder cowlook creates more than the others.
        Assert.Equal(["Ablage trash"], RolesOf(Folder("Trash"), Folder("Ablage", FolderRoles.Trash)));
        Assert.Equal(["Trash trash"], RolesOf(Folder("Papierkorb"), Folder("Trash")));

        static IEnumerable<string> RolesOf(params RemoteFolder[] folders)
        {
            var roles = FolderRoleResolver.Resolve([Folder("INBOX", FolderRoles.Inbox), .. folders]).ToDictionary(folder => folder.Path, folder => folder.Role);
            return folders.Where(folder => roles[folder.Path] is not null).Select(folder => $"{folder.Path} {roles[folder.Path]}");
        }
    }

    private static MessagePlaceDto Place(string at, bool isPinned = false) => new(new(Guid.NewGuid()), new(Guid.NewGuid()), new(Guid.NewGuid()), DateTimeOffset.Parse(at, CultureInfo.InvariantCulture), isPinned);

    private static RemoteFolder Folder(string path, string? specialUse = null, string? parent = null, bool isShared = false) =>
        new(path, path.Split('/')[^1], parent, specialUse, IsSelectable: true, isShared, 0, 0, "");
}
