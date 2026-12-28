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

    [Fact]
    public void Days_begin_at_midnight_where_the_person_is()
    {
        var filter = SearchParser.Parse("after:2026-12-01 vor:24.12.2026");
        Assert.Equal((new DateTime(2026, 12, 1), new DateTime(2026, 12, 24)), (filter.After!.Value.LocalDateTime, filter.Before!.Value.LocalDateTime));
    }
}
