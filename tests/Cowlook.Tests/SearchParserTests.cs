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
        { "larger:5mb", new(MinSize: 5 * 1024 * 1024) },
        { "https://example.org", new(Text: "https://example.org") },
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
            new(), new(Text: "harbour plan"), new(From: "Ben Carter", To: "ann@example.org", Subject: "The \"plan\""), new(IsUnread: true, IsFlagged: true, HasAttachments: true, IsPinned: true, IsImportant: true, HasInvitation: true),
            new(IsUnread: false, Category: "team", MinSize: 5 * 1024 * 1024), new(MinSize: 1500, After: new DateTimeOffset(day), Before: new DateTimeOffset(day.AddDays(3)))
        ];
        Assert.All(filters, filter => Assert.Equal(filter with { Subject = filter.Subject?.Replace("\"", "", StringComparison.Ordinal) }, SearchParser.Parse(SearchParser.Write(filter, isGerman))));
        Assert.Equal(isGerman ? "Plan von:\"Ben Carter\" ist:ungelesen" : "Plan from:\"Ben Carter\" is:unread", SearchParser.Write(new(Text: "Plan", From: "Ben Carter", IsUnread: true), isGerman));
    }

    [Fact]
    public void Days_begin_at_midnight_where_the_person_is()
    {
        var filter = SearchParser.Parse("after:2026-12-01 vor:24.12.2026");
        Assert.Equal((new DateTime(2026, 12, 1), new DateTime(2026, 12, 24)), (filter.After!.Value.LocalDateTime, filter.Before!.Value.LocalDateTime));
    }
}
