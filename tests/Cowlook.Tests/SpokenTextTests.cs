using Cowlook.Client.Core.Services;
using Xunit;

namespace Cowlook.Tests;

public sealed class SpokenTextTests
{
    [Fact]
    public void Quotes_and_long_addresses_are_not_read()
    {
        const string text = "Hello Ann. See https://www.example.org/a/b?c=1234567890 for more!\r\n\r\n---\r\n> You wrote this.\r\n >> And this.\r\nBye";
        Assert.Equal(["Ben", "Plan", "Hello Ann.", "See example.org for more!", "Bye"], SpokenText.From("Ben", "Plan", text));
        Assert.Equal(["One"], SpokenText.From(null, "", "One"));
    }

    [Fact]
    public void A_long_sentence_is_read_in_pieces_and_nothing_is_lost()
    {
        var text = string.Join(' ', Enumerable.Range(0, 200)) + new string('x', 500);
        var parts = SpokenText.From(null, null, text);
        Assert.All(parts, part => Assert.InRange(part.Length, 1, 220));
        Assert.Equal(text.Replace(" ", "", StringComparison.Ordinal), string.Concat(parts).Replace(" ", "", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("Wir treffen uns mit den Kollegen und ich bringe die Pläne mit.", "de")]
    [InlineData("We meet on Monday and you bring the plans for this project.", "en")]
    [InlineData("OK", "fr")]
    [InlineData("", "de", "de")]
    public void The_small_words_tell_the_language(string text, string expected, string fallback = "fr") => Assert.Equal(expected, SpokenText.GuessLanguage(text, fallback));
}
