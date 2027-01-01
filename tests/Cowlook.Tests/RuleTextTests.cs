using System.Reflection;
using System.Resources;
using System.Text.RegularExpressions;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Xunit;
using FilterIssueCodes = Cowlook.Core.Rules.FilterIssueCodes;
using FilterWarnings = Cowlook.Core.Rules.FilterWarnings;
using RuleActionKinds = Cowlook.Core.Rules.RuleActionKinds;
using RuleConditionKinds = Cowlook.Core.Rules.RuleConditionKinds;

namespace Cowlook.Tests;

/// <summary>The words for rules in both languages (specs/ui-04, section 8.3).</summary>
public sealed partial class RuleTextTests
{
    private static readonly Guid News = Guid.CreateVersion7();

    private static readonly RuleEntry Newsletter = new("News", true, "all",
        [new("from", Addresses: ["news@example.org"]), new("subject", Values: ["[list]", "digest"])], [new("hasAttachment")],
        [new("markAsRead"), new("moveToFolder", News)], StopProcessing: true);

    [Fact]
    public void A_rule_is_one_sentence_in_both_languages()
    {
        Assert.Equal("If the message is from news@example.org and the subject includes “[list]” or “digest”, unless the message has an attachment: "
            + "mark it as read, move it to “Newsletters” and stop processing more rules.", Describe("en", Newsletter));
        Assert.Equal("Wenn die Nachricht von news@example.org ist und der Betreff „[list]“ oder „digest“ enthält, außer wenn die Nachricht eine Anlage hat: "
            + "als gelesen markieren, in „Newsletters“ verschieben und keine weiteren Regeln anwenden.", Describe("de", Newsletter));

        var archive = new RuleEntry("All", true, "all", [new("all")], [], [new("copyToFolder", Guid.NewGuid())], StopProcessing: false);
        Assert.Equal("For every message: copy it to a deleted folder.", Describe("en", archive));
        Assert.Equal("Für jede Nachricht: in einen gelöschten Ordner kopieren.", Describe("de", archive));

        var marked = new RuleEntry("Marked", true, "all", [new("all")], [], [new("categorize", Category: "$label1"), new("categorize", Category: "travel")], StopProcessing: false);
        Assert.Equal("For every message: give it the category “Important” and give it the category “travel”.", Describe("en", marked));
        Assert.Equal("Für jede Nachricht: der Kategorie „Important“ zuordnen und der Kategorie „travel“ zuordnen.", Describe("de", marked));

        var size = new RuleEntry("Size", true, "any", [new("size", MinBytes: 1024, MaxBytes: 2 * 1024 * 1024), new("recipientIsMe", Scope: "only"), new("header", Values: ["1"], Name: "X-A")], [],
            [new("redirectTo", Recipients: ["a@example.org", "b@example.org", "c@example.org"])], StopProcessing: false);
        Assert.Equal("If the message has between 1 KB and 2.0 MB or I’m the only recipient or the header X-A includes “1”: "
            + "redirect it to a@example.org, b@example.org and c@example.org.", Describe("en", size));
    }

    [Fact]
    public void Rules_that_grow_by_themselves_stay_readable()
    {
        var ignored = new RuleEntry("Ignored", true, "any", [new("header", Values: ["a@x", "b@x"], Name: "References"), new("header", Values: ["a@x", "b@x"], Name: "In-Reply-To")], [], [new("delete")], StopProcessing: true);
        Assert.Equal("If the message belongs to a conversation you ignore: delete it and stop processing more rules.", Describe("en", ignored));
        Assert.StartsWith("Wenn die Nachricht zu einer Unterhaltung gehört, die Sie ignorieren: ", Describe("de", ignored), StringComparison.Ordinal);

        var blocked = new RuleEntry("Blocked", true, "all", [new("from", Addresses: [.. Enumerable.Range(1, 40).Select(number => $"{number}@x.example")])], [], [new("markAsJunk")], StopProcessing: false);
        Assert.StartsWith("If the message is from 1@x.example, 2@x.example, 3@x.example, 4@x.example, 5@x.example or 35 more: ", Describe("en", blocked), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(900, "900 B")]
    [InlineData(20_480, "20 KB")]
    [InlineData(1_572_864, "1,5 MB")]
    [InlineData(10_737_418_240, "10,0 GB")]
    public void Sizes_are_as_short_as_they_can_be(long bytes, string expected) => Assert.Equal(expected, new MailText("de", "de").Size(bytes));

    [Fact]
    public void Every_choice_of_the_model_has_words_and_every_word_exists_twice()
    {
        // Whatever the model can do is in the menus of the editor, and each entry of them leads back to its type.
        Assert.Equal(Constants(typeof(RuleConditionKinds)), RuleChoices.Conditions.SelectMany(group => group.Keys).Select(RuleChoices.TypeOf).Distinct().Order());
        Assert.Equal(Constants(typeof(RuleActionKinds)), RuleChoices.Actions.SelectMany(group => group.Keys).Order());
        Assert.Equal(Constants(typeof(RuleConditionKinds)), Constants(typeof(RuleConditionTypes)));
        Assert.Equal(Constants(typeof(RuleActionKinds)), Constants(typeof(RuleActionTypes)));
        foreach (var language in new[] { "en", "de" })
        {
            var text = new MailText(language, "en");
            foreach (var key in RuleChoices.Conditions.SelectMany(group => group.Keys))
            {
                Assert.Equal(key, RuleChoices.KeyOf(RuleChoices.Create(key, (RuleCondition?)null)));
                Assert.NotEmpty(text[$"Choice.{key}"] + text[$"Say.{key}"]);
            }

            Assert.All(RuleChoices.Actions.SelectMany(group => group.Keys), key => Assert.NotEmpty(text[$"Choice.{key}"] + text[$"Say.{key}"]));
            Assert.All(RuleChoices.Conditions.Concat(RuleChoices.Actions), choice => Assert.NotEmpty(text[$"Group.{choice.Group}"]));
            Assert.All(Constants(typeof(FilterIssueCodes)), code => Assert.NotEmpty(text[$"Error.{code}"]));
            Assert.All([FilterWarnings.MissingFolder, FilterWarnings.PolicyViolation, FilterWarnings.UnsupportedOnServer], code => Assert.NotEmpty(text[$"Warning.{code}"]));
        }

        var (english, german) = (Load("RuleResources"), Load("RuleResourcesDe"));
        Assert.Equal(english.Keys.Order(StringComparer.Ordinal), german.Keys.Order(StringComparer.Ordinal));
        Assert.All(english, entry => Assert.Equal(Placeholder().Matches(entry.Value).Select(match => match.Value).Order(), Placeholder().Matches(german[entry.Key]).Select(match => match.Value).Order()));
    }

    private static string Describe(string language, RuleEntry rule) => new RuleText(new MailText(language, "en"), id => id == News ? "Newsletters" : null, keyword => keyword == "$label1" ? "Important" : keyword).Describe(rule);

    private static IEnumerable<string> Constants(Type type) =>
        type.GetFields(BindingFlags.Public | BindingFlags.Static).Where(field => field.IsLiteral).Select(field => (string)field.GetRawConstantValue()!).Order();

    private static Dictionary<string, string> Load(string name)
    {
        using var reader = new ResourceReader(typeof(MailText).Assembly.GetManifestResourceStream($"Cowlook.Client.Resources.{name}.resources")!);
        return reader.Cast<System.Collections.DictionaryEntry>().ToDictionary(entry => (string)entry.Key, entry => (string)entry.Value!);
    }

    [GeneratedRegex(@"\{\d\}")]
    private static partial Regex Placeholder();
}
