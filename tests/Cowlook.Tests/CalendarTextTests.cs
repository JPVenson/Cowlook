using System.Collections;
using System.Globalization;
using System.Resources;
using System.Text.RegularExpressions;
using Cowlook.Client.Core.Services.Calendars;
using Cowlook.Contracts;
using Xunit;

namespace Cowlook.Tests;

/// <summary>What the calendar says about repetitions, with the texts the application ships.</summary>
public sealed partial class CalendarTextTests
{
    private static readonly DateOnly Start = new(2026, 12, 26);

    [Theory]
    [InlineData("daily", 1, "Every day", "Täglich")]
    [InlineData("daily", 3, "Every 3 days", "Alle 3 Tage")]
    [InlineData("weekly", 1, "Every week on Saturday", "Jede Woche am Samstag")]
    [InlineData("weekly", 2, "Every 2 weeks on Saturday", "Alle 2 Wochen am Samstag")]
    [InlineData("monthlyOnDay", 1, "Every month on day 26", "Jeden Monat am 26.")]
    [InlineData("monthlyOnWeekday", 1, "Every month on the fourth Saturday", "Jeden Monat am vierten Samstag")]
    [InlineData("yearlyOnDate", 1, "Every year on 26 December", "Jedes Jahr am 26. Dezember")]
    [InlineData("yearlyOnWeekday", 2, "Every 2 years on the fourth Saturday of December", "Alle 2 Jahre am vierten Samstag im Dezember")]
    public void Each_pattern_has_a_sentence_in_both_languages(string type, int interval, string english, string german)
    {
        var pattern = RecurrencePatterns.For(type, Start, interval, DayOfWeek.Monday);
        Assert.Equal(english, Sentences(false).Describe(new(pattern), Start));
        Assert.Equal(german, Sentences(true).Describe(new(pattern), Start));
        Assert.Equal($"{english} until 30 June 2027", Sentences(false).Describe(new(pattern, Until: new(2027, 6, 30)), Start));
        Assert.Equal($"{german} bis 30. Juni 2027", Sentences(true).Describe(new(pattern, Until: new(2027, 6, 30)), Start));
        Assert.Equal($"{english}, 10 times", Sentences(false).Describe(new(pattern, Count: 10), Start));
        Assert.Equal($"{german}, 10 Mal", Sentences(true).Describe(new(pattern, Count: 10), Start));
    }

    [Fact]
    public void Several_days_are_named_in_the_order_of_the_week()
    {
        var pattern = RecurrencePatterns.For("weekly", new(2026, 12, 16), 2, DayOfWeek.Monday, ["monday", "sunday"]);
        Assert.Equal("Every 2 weeks on Monday, Wednesday and Sunday", Sentences(false).Describe(new(pattern), Start));
        Assert.Equal("Alle 2 Wochen am Sonntag, Montag und Mittwoch", Sentences(true).Describe(new(pattern with { FirstDayOfWeek = "sunday" }), Start));
        Assert.Equal("Every week on every workday", Sentences(false).Describe(new(new("weekly", 1, ["monday", "tuesday", "wednesday", "thursday", "friday"])), Start));
        Assert.Equal("Custom recurrence", Sentences(false).Describe(new(Rule: "FREQ=YEARLY;BYWEEKNO=20"), Start));
        Assert.Equal("Does not repeat", Sentences(false).Describe(null, Start));
    }

    [Theory]
    [InlineData("2026-12-01", "first")]
    [InlineData("2026-12-22", "fourth")]
    [InlineData("2026-12-25", "fourth,last")]
    [InlineData("2026-12-29", "last")]
    public void The_last_weekday_of_a_month_can_be_called_so(string date, string positions) =>
        Assert.Equal(positions.Split(','), RecurrencePatterns.PositionsOf(DateOnly.Parse(date, null)));

    [Fact]
    public void A_new_start_takes_its_pattern_along_but_not_what_was_chosen()
    {
        var (monday, thursday) = (new DateOnly(2026, 12, 14), new DateOnly(2026, 12, 17));
        var weekly = RecurrencePatterns.For("weekly", monday, 2, DayOfWeek.Monday, ["monday", "friday"]);
        Assert.Equal(["thursday", "friday"], RecurrencePatterns.Follow(weekly, monday, thursday, DayOfWeek.Monday).DaysOfWeek!);
        Assert.Equal(17, RecurrencePatterns.Follow(RecurrencePatterns.For("monthlyOnDay", monday, 1, DayOfWeek.Monday), monday, thursday, DayOfWeek.Monday).DayOfMonth);
        var last = RecurrencePatterns.For("monthlyOnWeekday", new(2026, 12, 25), 1, DayOfWeek.Monday, position: "last");
        Assert.Equal("last", RecurrencePatterns.Follow(last, new(2026, 12, 25), new(2026, 12, 31), DayOfWeek.Monday).Position);
        Assert.Equal("third", RecurrencePatterns.Follow(last, new(2026, 12, 25), thursday, DayOfWeek.Monday).Position);
    }

    [Fact]
    public void Every_text_exists_in_both_languages_with_the_same_gaps()
    {
        var english = Texts(false).GetResourceSet(CultureInfo.InvariantCulture, true, false)!.Cast<DictionaryEntry>().ToDictionary(entry => (string)entry.Key, entry => (string)entry.Value!);
        var german = Texts(true).GetResourceSet(CultureInfo.InvariantCulture, true, false)!.Cast<DictionaryEntry>().ToDictionary(entry => (string)entry.Key, entry => (string)entry.Value!);
        Assert.Equal(english.Keys.Order(StringComparer.Ordinal), german.Keys.Order(StringComparer.Ordinal));
        Assert.All(english, entry => Assert.Equal(Gaps(entry.Value), Gaps(german[entry.Key])));
    }

    /// <summary>A text with a gap has to be filled, and one without has nothing to fill.</summary>
    [Fact]
    public void Texts_with_gaps_are_filled_and_all_others_are_shown_as_they_are()
    {
        var texts = Texts(false).GetResourceSet(CultureInfo.InvariantCulture, true, false)!.Cast<DictionaryEntry>().ToDictionary(entry => (string)entry.Key, entry => (string)entry.Value!);
        var source = string.Concat(Directory.EnumerateFiles(Path.Combine(RepositoryRoot(), "src", "Cowlook.Client"), "*.*", SearchOption.AllDirectories)
            .Where(path => path.EndsWith(".razor", StringComparison.Ordinal) || (path.EndsWith(".cs", StringComparison.Ordinal) && !path.Contains("/obj/", StringComparison.Ordinal))).Select(File.ReadAllText));
        Assert.True(ShownAsIs().Count(source) > 100 && Filled().Count(source) > 10);
        Assert.All(ShownAsIs().Matches(source), match => Assert.Empty(Gaps(texts[match.Groups[1].Value])));
        Assert.All(Filled().Matches(source), match => Assert.NotEmpty(Gaps(texts[$"Calendar.{match.Groups[1].Value}"])));
    }

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(directory.FullName, "Cowlook.slnx")))
        {
            directory = directory.Parent ?? throw new DirectoryNotFoundException("Could not locate the repository root.");
        }

        return directory.FullName;
    }

    private static IEnumerable<string> Gaps(string text) => Gap().Matches(text).Select(match => match.Value).Distinct().Order(StringComparer.Ordinal);

    private static RecurrenceText Sentences(bool isGerman) =>
        new(key => Texts(isGerman).GetString($"Calendar.{key}", CultureInfo.InvariantCulture)!, CultureInfo.GetCultureInfo(isGerman ? "de-DE" : "en-GB"));

    private static ResourceManager Texts(bool isGerman) => new($"Cowlook.Client.Resources.CalendarResources{(isGerman ? "De" : "")}", typeof(Cowlook.Client.Routes).Assembly);

    [GeneratedRegex("""[Tt]ext\["(Calendar\.[A-Za-z.0-9]+)"\]""")]
    private static partial Regex ShownAsIs();

    [GeneratedRegex("""\.Say\("([A-Za-z.0-9]+)",""")]
    private static partial Regex Filled();

    [GeneratedRegex("""\{\d\}""")]
    private static partial Regex Gap();
}
