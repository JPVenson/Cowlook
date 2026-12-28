using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Xunit;

namespace Cowlook.Tests;

/// <summary>Small things that make the day easier.</summary>
public sealed class ComfortTests
{
    [Fact]
    public void Searches_are_remembered_once_and_forgotten_with_the_session()
    {
        using var session = new ClientSession(new ClientServiceTests.FakeNavigator());
        var history = new SearchHistory(session);
        foreach (var search in new[] { "har", "harbour", "x", "Bank ", "harbour" })
        {
            history.Add(search);
        }

        Assert.Equal(["harbour", "Bank"], history.Items);
        for (var number = 10; number < 30; number++)
        {
            history.Add($"{number}");
        }

        Assert.Equal(6, history.Items.Count);
        Assert.Equal("29", history.Items[0]);
        session.End();
        Assert.Empty(history.Items);
    }

    [Theory]
    [InlineData("Ben Carter", "Ben", "Carter")]
    [InlineData("Carter, Ben", "Ben", "Carter")]
    [InlineData("Ana Maria de Souza", "Ana Maria de", "Souza")]
    [InlineData("Newsletter", "", "Newsletter")]
    [InlineData("ben@example.org", "", "")]
    [InlineData(null, "", "")]
    public void The_sender_of_a_message_becomes_a_contact(string? name, string given, string family)
    {
        var form = ContactForm.From(new Contracts.MailAddress(name, "ben@example.org"));
        Assert.Equal((given, family, "ben@example.org"), (form.Given, form.Family, form.Emails.Single().Text));
    }

    [Theory]
    [InlineData("en", "auto", "28/12/2026")]
    [InlineData("de", "auto", "28.12.2026")]
    [InlineData("de", "iso", "2026-12-28")]
    [InlineData("en", "dmyDots", "28.12.2026")]
    [InlineData("de", "dmySlashes", "28/12/2026")]
    [InlineData("de", "mdySlashes", "12/28/2026")]
    public void A_person_decides_how_dates_are_written(string language, string format, string expected) =>
        Assert.Equal($"{expected} 5:05 PM", new DateTime(2026, 12, 28, 17, 5, 0).ToString("g", new MailText(language, "en", "12h", format).Culture), ignoreCase: true);

    [Theory]
    [InlineData("en", "auto", "17:05")]
    [InlineData("de", "auto", "17:05")]
    [InlineData("en", "24h", "17:05")]
    [InlineData("en", "12h", "5:05 pm")]
    [InlineData("de", "12h", "5:05 PM")]
    public void A_person_decides_how_times_are_written(string language, string format, string expected) =>
        Assert.Equal(expected, new DateTime(2026, 12, 28, 17, 5, 0).ToString("t", new MailText(language, "en", format).Culture));
}
