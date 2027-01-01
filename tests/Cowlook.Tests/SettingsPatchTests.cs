using System.Text.Json;
using Cowlook.Contracts;
using Cowlook.Core.Settings;
using Xunit;

namespace Cowlook.Tests;

public sealed class SettingsPatchTests
{
    private static readonly Dictionary<string, string> Nothing = [];

    [Fact]
    public void Defaults_apply_until_the_user_chooses_something()
    {
        Assert.Equal("system", SettingsCatalog.Effective(Nothing, SettingsCatalog.Theme));
        Assert.Equal("auto", SettingsCatalog.Effective(Nothing, SettingsCatalog.Language));
        Assert.Equal("cozy", SettingsCatalog.Effective(Nothing, SettingsCatalog.Density));
        Assert.Equal("1", SettingsCatalog.Effective(Nothing, SettingsCatalog.PreviewLines));
        Assert.Equal("right", SettingsCatalog.Effective(Nothing, SettingsCatalog.ReadingPanePosition));
        Assert.Equal("true", SettingsCatalog.Effective(Nothing, SettingsCatalog.SenderFirst));
    }

    [Fact]
    public void A_patch_leaves_other_choices_and_the_previous_values_alone()
    {
        var before = Parse("""{"appearance":{"theme":"dark"},"general":{"language":"de"}}""").Apply(Nothing);
        var after = Parse("""{"mail":{"list":{"density":"compact","previewLines":0,"senderFirst":false}}}""").Apply(before);
        Assert.Equal(2, before.Count);
        Assert.Equal("dark", after[SettingsCatalog.Theme]);
        Assert.Equal(("compact", "0", "false"),
            (after[SettingsCatalog.Density], after[SettingsCatalog.PreviewLines], after[SettingsCatalog.SenderFirst]));
    }

    [Theory]
    [InlineData("auto")]
    [InlineData("Europe/Berlin")]
    [InlineData("America/Argentina/Buenos_Aires")]
    public void A_time_zone_is_any_the_world_knows(string zone)
    {
        var after = Parse($$$"""{"general":{"timeZone":"{{{zone}}}"}}""").Apply(Nothing);
        Assert.Equal(zone, after[SettingsCatalog.TimeZone]);
    }

    [Fact]
    public void Favourite_categories_are_kept_in_their_order_and_checked_one_by_one()
    {
        Assert.Equal("work,$label1,to-do_2", Read("""["work","$label1","to-do_2"]""").Apply(Nothing)[SettingsCatalog.FavouriteCategories]);
        Assert.Equal("", SettingsCatalog.Effective(Nothing, SettingsCatalog.FavouriteCategories));
        Assert.Empty(Read($"[{Many(Category.MaxFavourites)}]").Errors);

        string[] refused = ["{}", "[null]", "[1]", """[""]""", """["Work"]""", """["a,b"]""", """["work","work"]""", $"""["{new string('a', 41)}"]""", $"[{Many(Category.MaxFavourites + 1)}]"];
        Assert.All(refused, list => Assert.Equal(("/mail/folders/categories", "invalid-value"), Read(list).Errors.Select(error => (error.Pointer, error.Code)).Single()));

        static SettingsPatch Read(string list) => Parse($$$$"""{"mail":{"folders":{"categories":{{{{list}}}}}}}""");
        static string Many(int count) => string.Join(',', Enumerable.Range(1, count).Select(number => $"\"label-{number}\""));
    }

    [Fact]
    public void Searches_are_kept_in_their_order_and_checked_one_by_one()
    {
        const string first = """{"id":"01a2b409-7ef6-7305-877e-000000000001","name":"Invoices","search":"has:attachment \u0022Rechnung\u0022"}""";
        const string second = """{"id":"01a2b409-7ef6-7305-877e-000000000002","name":"Zum Übel","search":"plan","folderId":"01a2b409-7ef6-7305-877e-000000000003"}""";
        var after = Read($"[{second},{first}]").Apply(Nothing);
        var searches = JsonSerializer.Deserialize(SettingsCatalog.Effective(after, SettingsCatalog.SavedSearches), CowlookJsonContext.Default.SavedSearchArray)!;
        Assert.Equal([("Zum Übel", "plan", true), ("Invoices", "has:attachment \"Rechnung\"", false)], searches.Select(search => (search.Name, search.Search, search.FolderId is not null)));
        Assert.Equal("[]", SettingsCatalog.Effective(Nothing, SettingsCatalog.SavedSearches));

        string[] refused =
        [
            "{}", $"[{first},{first}]", "[null]", "[1]", """[{"id":"x","name":"a","search":"b"}]""", """[{"name":"a","search":"b"}]""", first.Replace("Invoices", " ", StringComparison.Ordinal),
            $"[{first.Replace("Invoices", " ", StringComparison.Ordinal)}]", $"[{first.Replace("Invoices", new string('a', 101), StringComparison.Ordinal)}]", $"[{second.Replace("plan", new string('a', 513), StringComparison.Ordinal)}]",
            $"[{second.Replace("\"search\":\"plan\",", "", StringComparison.Ordinal)}]", $"[{string.Join(',', Enumerable.Range(0, 31).Select(_ => first.Replace("01a2b409-7ef6-7305-877e-000000000001", $"{Guid.CreateVersion7()}", StringComparison.Ordinal)))}]"
        ];
        Assert.All(refused, list => Assert.Equal(("/mail/folders/searches", "invalid-value"), Read(list).Errors.Select(error => (error.Pointer, error.Code)).Single()));

        static SettingsPatch Read(string list) => Parse($$$$"""{"mail":{"folders":{"searches":{{{{list}}}}}}}""");
    }

    [Fact]
    public void Quick_steps_say_everything_that_has_to_be_known_to_do_them()
    {
        const string step = """{"id":"01a2b409-7ef6-7305-877e-000000000001","name":"File","actions":[{"type":"setRead","value":true},{"type":"move","folderId":"01a2b409-7ef6-7305-877e-000000000003"}]}""";
        var stored = JsonSerializer.Deserialize(SettingsCatalog.Effective(Read(step).Apply(Nothing), SettingsCatalog.QuickSteps), CowlookJsonContext.Default.QuickStepArray)!;
        Assert.Equal(("File", 2, "move"), (stored[0].Name, stored[0].Actions.Count, stored[0].Actions[1].Type));

        // The words of the client are not stored, because they follow from the rest.
        Assert.DoesNotContain("isComplete", SettingsCatalog.Effective(Read(step).Apply(Nothing), SettingsCatalog.QuickSteps), StringComparison.OrdinalIgnoreCase);
        string[] refused =
        [
            step.Replace("\"value\":true", "\"value\":null", StringComparison.Ordinal), step.Replace("setRead", "purge", StringComparison.Ordinal), step.Replace("\"File\"", "\" \"", StringComparison.Ordinal),
            step.Replace("{\"type\":\"setRead\",\"value\":true}", "{\"type\":\"archive\"}", StringComparison.Ordinal), step.Replace("\"folderId\"", "\"folder\"", StringComparison.Ordinal),
            """{"id":"01a2b409-7ef6-7305-877e-000000000001","name":"Nothing","actions":[]}""", """{"id":"01a2b409-7ef6-7305-877e-000000000001","name":"Nothing"}""", "null"
        ];
        Assert.All(refused, text => Assert.Equal("/mail/quickSteps", Assert.Single(Read(text).Errors).Pointer));

        static SettingsPatch Read(string item) => Parse($$$"""{"mail":{"quickSteps":[{{{item}}}]}}""");
    }

    [Theory]
    [InlineData("""["trash","read","read"]""", "read,trash")]
    [InlineData("[]", "")]
    public void Chosen_commands_are_kept_in_their_order(string chosen, string expected) =>
        Assert.Equal(expected, SettingsCatalog.Effective(Parse($$$$"""{"mail":{"actions":{"row":{{{{chosen}}}}}}}""").Apply(Nothing), SettingsCatalog.RowActions));

    [Fact]
    public void Each_side_of_a_row_has_one_command_or_none()
    {
        Assert.Equal(("trash", "archive"), (SettingsCatalog.Effective(Nothing, SettingsCatalog.SwipeLeft), SettingsCatalog.Effective(Nothing, SettingsCatalog.SwipeRight)));
        var after = Parse("""{"mail":{"actions":{"swipeLeft":"none"}}}""").Apply(Nothing);
        Assert.Equal((SettingsCatalog.SwipeLeft, "none"), (Assert.Single(after).Key, after[SettingsCatalog.SwipeLeft]));
        Assert.All(ActionSettings.SwipeChoices, choice => Assert.Empty(Parse($$$$"""{"mail":{"actions":{"swipeRight":"{{{{choice}}}}"}}}""").Errors));
        Assert.Equal("/mail/actions/swipeRight", Assert.Single(Parse("""{"mail":{"actions":{"swipeRight":"junk"}}}""").Errors).Pointer);
        Assert.Equal("/mail/actions/swipeRight", Assert.Single(Parse("""{"mail":{"actions":{"swipeRight":["trash"]}}}""").Errors).Pointer);
    }

    [Fact]
    public void Null_resets_a_leaf_or_a_whole_branch()
    {
        var before = Parse("""
            {"appearance":{"theme":"dark"},"general":{"language":"de"},"mail":{"list":{"density":"compact"},"readingPane":{"position":"right"}}}
            """).Apply(Nothing);
        var after = Parse("""{"mail":null,"appearance":{"theme":null}}""").Apply(before);
        Assert.Equal(SettingsCatalog.Language, Assert.Single(after).Key);
    }

    [Theory]
    [InlineData("""{"mail":{"list":{"highlights":[{"id":"01a2b409-7ef6-7305-877e-000000000001","color":"red"}]}}}""", "/mail/list/highlights", "invalid-value")]
    [InlineData("""{"mail":{"list":{"highlights":[{"id":"01a2b409-7ef6-7305-877e-000000000001","color":"url(x)","from":"ben"}]}}}""", "/mail/list/highlights", "invalid-value")]
    [InlineData("""{"mail":{"list":{"previewLines":3}}}""", "/mail/list/previewLines", "invalid-value")]
    [InlineData("""{"mail":{"list":{"previewLines":-2}}}""", "/mail/list/previewLines", "invalid-value")]
    [InlineData("""{"mail":{"list":{"previewLines":"1"}}}""", "/mail/list/previewLines", "invalid-value")]
    [InlineData("""{"mail":{"list":{"previewLines":0.5}}}""", "/mail/list/previewLines", "invalid-value")]
    [InlineData("""{"mail":{"list":{"senderFirst":"false"}}}""", "/mail/list/senderFirst", "invalid-value")]
    [InlineData("""{"mail":{"list":{"senderFirst":0}}}""", "/mail/list/senderFirst", "invalid-value")]
    [InlineData("""{"mail":{"list":{"leadingElement":"initials"}}}""", "/mail/list/leadingElement", "invalid-value")]
    [InlineData("""{"mail":{"readingPane":{"position":"left"}}}""", "/mail/readingPane/position", "invalid-value")]
    [InlineData("""{"appearance":{"lightReadingPane":"yes"}}""", "/appearance/lightReadingPane", "invalid-value")]
    [InlineData("""{"general":{"dateFormat":"d.M."}}""", "/general/dateFormat", "invalid-value")]
    [InlineData("""{"general":{"timeZone":"Mars/Olympus"}}""", "/general/timeZone", "invalid-value")]
    [InlineData("""{"general":{"timeZone":1}}""", "/general/timeZone", "invalid-value")]
    [InlineData("""{"general":{"shortcuts":"no"}}""", "/general/shortcuts", "invalid-value")]
    [InlineData("""{"mail":{"compose":{"defaultFormat":"rtf"}}}""", "/mail/compose/defaultFormat", "invalid-value")]
    [InlineData("""{"mail":{"compose":{"defaultReply":"forward"}}}""", "/mail/compose/defaultReply", "invalid-value")]
    [InlineData("""{"general":{"startPage":"notes"}}""", "/general/startPage", "invalid-value")]
    [InlineData("""{"general":{"keyScheme":"vi"}}""", "/general/keyScheme", "invalid-value")]
    [InlineData("""{"general":{"peopleOrder":"age"}}""", "/general/peopleOrder", "invalid-value")]
    [InlineData("""{"mail":{"actions":{"row":["sweep"]}}}""", "/mail/actions/row", "invalid-value")]
    [InlineData("""{"mail":{"actions":{"bar":"trash"}}}""", "/mail/actions/bar", "invalid-value")]
    [InlineData("""{"calendar":{"workDays":[]}}""", "/calendar/workDays", "invalid-value")]
    [InlineData("""{"calendar":{"workDays":["monday","someday"]}}""", "/calendar/workDays", "invalid-value")]
    [InlineData("""{"calendar":{"workingHours":{"start":"24:00"}}}""", "/calendar/workingHours/start", "invalid-value")]
    [InlineData("""{"calendar":{"timeScaleMinutes":20}}""", "/calendar/timeScaleMinutes", "invalid-value")]
    [InlineData("""{"calendar":{"secondTimeZone":"Mars/Olympus"}}""", "/calendar/secondTimeZone", "invalid-value")]
    [InlineData("""{"calendar":{"defaultDurationMinutes":25}}""", "/calendar/defaultDurationMinutes", "invalid-value")]
    [InlineData("""{"calendar":{"shorten":"both"}}""", "/calendar/shorten", "invalid-value")]
    [InlineData("""{"calendar":{"shortenShort":30}}""", "/calendar/shortenShort", "invalid-value")]
    [InlineData("""{"calendar":{"shortenLong":8}}""", "/calendar/shortenLong", "invalid-value")]
    [InlineData("""{"calendar":{"hoursByDay":[{"day":"friday","start":"17:00","end":"08:00"}]}}""", "/calendar/hoursByDay", "invalid-value")]
    [InlineData("""{"calendar":{"hoursByDay":[{"day":"someday","start":"08:00","end":"17:00"}]}}""", "/calendar/hoursByDay", "invalid-value")]
    [InlineData("""{"calendar":{"hoursByDay":[{"day":"friday","start":"08:00","end":"17:00"},{"day":"friday","start":"09:00","end":"17:00"}]}}""", "/calendar/hoursByDay", "invalid-value")]
    [InlineData("""{"mail":{"compose":{"signatures":[{"forNew":"01a2b409-7ef6-7305-877e-000000000001"}]}}}""", "/mail/compose/signatures", "invalid-value")]
    [InlineData("""{"mail":{"compose":{"signatures":[{"accountId":"01a2b409-7ef6-7305-877e-000000000001"},{"accountId":"01a2b409-7ef6-7305-877e-000000000001"}]}}}""", "/mail/compose/signatures", "invalid-value")]
    [InlineData("""{"mail":{"folders":{"people":[{"address":"nobody"}]}}}""", "/mail/folders/people", "invalid-value")]
    [InlineData("""{"mail":{"folders":{"people":[{"address":"ann@example.org"},{"address":"Ann@Example.org"}]}}}""", "/mail/folders/people", "invalid-value")]
    [InlineData("""{"viewState":{"calendar":{"dayCount":8}}}""", "/viewState/calendar/dayCount", "invalid-value")]
    [InlineData("""{"appearance":{"theme":"dark","a/b~":0}}""", "/appearance/a~1b~0", "unknown-key")]
    [InlineData("""{"appearance.theme":"dark"}""", "/appearance.theme", "unknown-key")]
    [InlineData("""{"general":{"language":"en","language":"de"}}""", "/general/language", "duplicate-key")]
    [InlineData("""{"general":"en"}""", "/general", "invalid-type")]
    [InlineData("[]", "", "invalid-type")]
    public void An_unacceptable_value_is_reported_with_its_place(string patch, string place, string code)
    {
        var error = Assert.Single(Parse(patch).Errors);
        Assert.Equal((place, code), (error.Pointer, error.Code));
    }

    [Fact]
    public void An_invalid_patch_reports_every_error_and_cannot_be_applied()
    {
        var patch = Parse("""{"general":{"language":"en"},"mail":{"list":{"density":"dense"}},"new":0}""");
        Assert.Equal(["/mail/list/density", "/new"], patch.Errors.Select(error => error.Pointer));
        Assert.Throws<InvalidOperationException>(() => patch.Apply(Nothing));
    }

    private static SettingsPatch Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        return new(document.RootElement);
    }
}
