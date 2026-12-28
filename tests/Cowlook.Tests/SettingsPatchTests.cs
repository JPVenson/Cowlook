using System.Text.Json;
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
    public void Null_resets_a_leaf_or_a_whole_branch()
    {
        var before = Parse("""
            {"appearance":{"theme":"dark"},"general":{"language":"de"},"mail":{"list":{"density":"compact"},"readingPane":{"position":"right"}}}
            """).Apply(Nothing);
        var after = Parse("""{"mail":null,"appearance":{"theme":null}}""").Apply(before);
        Assert.Equal(SettingsCatalog.Language, Assert.Single(after).Key);
    }

    [Theory]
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
    [InlineData("""{"calendar":{"workDays":[]}}""", "/calendar/workDays", "invalid-value")]
    [InlineData("""{"calendar":{"workDays":["monday","someday"]}}""", "/calendar/workDays", "invalid-value")]
    [InlineData("""{"calendar":{"workingHours":{"start":"24:00"}}}""", "/calendar/workingHours/start", "invalid-value")]
    [InlineData("""{"calendar":{"timeScaleMinutes":20}}""", "/calendar/timeScaleMinutes", "invalid-value")]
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
