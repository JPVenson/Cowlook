using Cowlook.Client.Core.Services;
using Cowlook.Contracts;
using Xunit;

namespace Cowlook.Tests;

public sealed class SearchParserTests
{
    public static TheoryData<string, MessageFilter> Searches => new()
    {
        { "harbour plan", new(Text: "harbour plan") },
        { "from:anna report", new(Text: "report", From: "anna") },
        { "from:\"Ben Carter\" has:attachment", new(From: "Ben Carter", HasAttachments: true) },
        { "von:anna ist:ungelesen betreff:Plan", new(From: "anna", Subject: "Plan", IsUnread: true) },
        { "file:plan.pdf datei:\"north quay\"", new(FileName: "north quay") },
        { "larger:5mb", new(MinSize: 5 * 1024 * 1024) },
        { "https://example.org", new(Text: "https://example.org") },
        { "to:me an:ben@example.org", new(To: "ben@example.org", IsToMe: true) },
        { "an:mich", new(IsToMe: true) },
        { "after:-3d before:d", new(Text: "after:-3d before:d") },
        { "has:nothing", new(Text: "has:nothing") },
        { "from:", new(Text: "from:") },
        { "\"exact words\"", new(Text: "exact words") },
        { "", new() }
    };

    [Theory]
    [MemberData(nameof(Searches))]
    public void Conditions_are_understood_and_everything_else_is_a_word(string text, MessageFilter expected) => Assert.Equal(expected, SearchParser.Parse(text));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void What_the_form_writes_is_understood_as_if_it_was_typed(bool isGerman)
    {
        var day = new DateTime(2026, 12, 1);
        MessageFilter[] filters =
        [
            new(), new(Text: "harbour plan"), new(From: "Ben Carter", To: "ann@example.org", Subject: "The \"plan\""), new(IsUnread: true, IsFlagged: true, HasAttachments: true, IsPinned: true, IsImportant: true, HasInvitation: true, IsToMe: true),
            new(IsUnread: false, Category: "team", MinSize: 5 * 1024 * 1024), new(MinSize: 1500, After: new DateTimeOffset(day), Before: new DateTimeOffset(day.AddDays(3)))
        ];
        Assert.All(filters, filter => Assert.Equal(filter with { Subject = filter.Subject?.Replace("\"", "", StringComparison.Ordinal) }, SearchParser.Parse(SearchParser.Write(filter, isGerman))));
        Assert.Equal(isGerman ? "Plan von:\"Ben Carter\" ist:ungelesen" : "Plan from:\"Ben Carter\" is:unread", SearchParser.Write(new(Text: "Plan", From: "Ben Carter", IsUnread: true), isGerman));
    }

    [Fact]
    public void Some_days_move_along_and_the_form_leaves_them_as_they_are()
    {
        (string Text, DateTime Day)[] days =
        [
            ("7d", DateTime.Today.AddDays(-7)), ("7t", DateTime.Today.AddDays(-7)), ("2W", DateTime.Today.AddDays(-14)), ("1y", DateTime.Today.AddYears(-1)), ("1j", DateTime.Today.AddYears(-1)),
            ("today", DateTime.Today), ("gestern", DateTime.Today.AddDays(-1))
        ];
        Assert.All(days, day => Assert.Equal(day.Day, SearchParser.Parse($"after:{day.Text}").After!.Value.LocalDateTime));

        const string typed = "plan nach:7t before:today";
        var filter = SearchParser.Parse(typed);
        Assert.Equal("plan is:unread after:7t before:today", SearchParser.Write(filter with { IsUnread = true }, isGerman: false, typed));
        Assert.Equal("plan after:2026-12-01 before:today", SearchParser.Write(filter with { After = new DateTimeOffset(new DateTime(2026, 12, 1)) }, isGerman: false, typed));
    }

    [Fact]
    public void A_saved_search_keeps_what_was_chosen_beside_it()
    {
        var folder = Guid.CreateVersion7();
        var view = new ListView("plan after:7d", IsEverywhere: false, Filter: "toMe", Category: "$label1");
        Assert.Equal("plan after:7d to:me category:$label1", view.ToSearch(isGerman: false));
        var saved = new SavedSearch(Guid.CreateVersion7(), "Plans", view.ToSearch(isGerman: false), folder);
        Assert.False(view.Shows(saved, folder));
        var opened = new ListView(saved.Search, IsEverywhere: false);
        Assert.Equal(view.ToFilter(), opened.ToFilter());
        Assert.True(opened.Shows(saved, folder));
        Assert.False(opened.Shows(saved, Guid.CreateVersion7()));
        Assert.False((opened with { IsEverywhere = true }).Shows(saved, folder));
        Assert.True((opened with { IsEverywhere = true, IsInBody = true }).Shows(saved with { FolderId = null }, folder));
    }

    [Fact]
    public void Days_begin_at_midnight_where_the_person_is()
    {
        var filter = SearchParser.Parse("after:2026-12-01 vor:24.12.2026");
        Assert.Equal((new DateTime(2026, 12, 1), new DateTime(2026, 12, 24)), (filter.After!.Value.LocalDateTime, filter.Before!.Value.LocalDateTime));
    }
}
