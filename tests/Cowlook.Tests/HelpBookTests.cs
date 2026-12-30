using Cowlook.Client.Components.Settings;
using Cowlook.Client.Core.Services.Help;
using Cowlook.Client.Services;
using Xunit;

namespace Cowlook.Tests;

public sealed class HelpBookTests
{
    private static readonly HelpBook English = HelpBooks.In("en"), German = HelpBooks.In("de");

    [Fact]
    public void Headings_lists_names_and_things_to_type_are_understood()
    {
        var book = HelpBook.Parse("# Guide\n\nFor all.\n\n<!-- mail -->\n## Mail\n\n- **Find** it with `from:ann`.\n- Two * three ** four\nText\n");
        Assert.Equal(("Guide", "For all."), (book.Title, book.Lead.Single().Text));
        var chapter = Assert.Single(book.Chapters);
        Assert.Equal(("mail", "Mail"), (chapter.Id, chapter.Title));
        Assert.Equal([new("Find", HelpRunKind.Strong), new(" it with "), new("from:ann", HelpRunKind.Code), new(".")], chapter.Blocks[0].Runs);
        Assert.Equal([(true, "Find it with from:ann."), (true, "Two * three ** four"), (false, "Text")], chapter.Blocks.Select(block => (block.IsItem, block.Text)));
    }

    [Fact]
    public void A_search_wants_every_word_and_no_umlauts()
    {
        Assert.Contains("p12", Assert.Single(Assert.Single(German.Find("p12 SCHLUSSEL")).Blocks).Text, StringComparison.Ordinal);
        Assert.Empty(English.Find("p12 calendar"));
        Assert.Empty(English.Find("  "));

        // The chapter is about calendars, so its paragraphs need not say so again.
        Assert.Contains(English.Find("calendar f2"), chapter => chapter.Id == "calendar");
    }

    [Fact]
    public void Both_languages_say_the_same_in_the_same_order()
    {
        Assert.Equal(English.Chapters.Select(chapter => (chapter.Id, chapter.Blocks.Count)), German.Chapters.Select(chapter => (chapter.Id, chapter.Blocks.Count)));
        Assert.Equal(["start", "mail", "rules", "calendar", "sharing", "mailboxes", "people", "settings", "limits", "trouble"], English.Chapters.Select(chapter => chapter.Id));
        foreach (var (english, german) in English.Chapters.Zip(German.Chapters).SelectMany(pair => pair.First.Blocks.Zip(pair.Second.Blocks)))
        {
            Assert.Equal(english.IsItem, german.IsItem);
            Assert.True(PagesIn(english, "en").Order().SequenceEqual(PagesIn(german, "de").Order()), $"{english.Text}\n{german.Text}");
        }
    }

    [Theory]
    [InlineData("en")]
    [InlineData("de")]
    public void Every_setting_the_guide_names_exists(string language)
    {
        var pages = HelpBooks.In(language).Chapters.SelectMany(chapter => chapter.Blocks).SelectMany(block => PagesIn(block, language)).ToList();
        Assert.True(pages.Count > 15);
        Assert.All(pages, page => Assert.False(page.EndsWith('?'), page));
    }

    /// <summary>The pages of the settings a paragraph leads to, or the path with a question mark.</summary>
    private static IEnumerable<string> PagesIn(HelpBlock block, string language)
    {
        var text = new MailText(language, "en");
        return block.Runs.Where(run => run.Text.StartsWith($"{text["Settings"]} >", StringComparison.Ordinal)).Select(run => SettingsDialog.FindPage(text, run.Text) ?? $"{run.Text}?");
    }
}
