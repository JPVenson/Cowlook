using System.Text;
using System.Text.Json;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Rules;
using Cowlook.Core.Sogo;
using Cowlook.Providers.Sieve.Script;
using NodaTime;
using Xunit;

namespace Cowlook.Providers.Sieve.Tests;

/// <summary>What becomes of somebody's filters in SOGo. The two files in <c>Sogo</c> are of a real one and describe the same mailbox.</summary>
public sealed class SogoTests
{
    private static readonly FolderId Inbox = Folder(11), Bills = Folder(12), Large = Folder(13), Builds = Folder(14), Archive = Folder(15), Copies = Folder(16), Tickets = Folder(17);

    private static readonly FilterContext Context = Sample.Context with
    {
        Folders = new Dictionary<FolderId, string>
        {
            [Inbox] = "INBOX", [Bills] = "INBOX/Rechnungen", [Large] = "Entwürfe & Größe/Übergroß", [Builds] = "CI", [Archive] = "Archive", [Copies] = "Kopien", [Tickets] = "Tickets",
            [Sample.Trash] = "Trash", [Sample.Junk] = "Junk"
        }
    };

    private static readonly SogoConverter Converter = new(Context, Sample.Rules);

    /// <summary>mailcow lists the inbox of somebody else below their name, other servers under it. A script can have both.</summary>
    [Theory]
    [InlineData("Shared/nas@example.org/INBOX", "Shared/nas@example.org/INBOX", null)]
    [InlineData("Shared/nas@example.org", "Shared/nas@example.org/INBOX", null)]
    [InlineData("Shared/nas@example.org/Backups", "Shared/nas@example.org/Backups", null)]
    [InlineData("Shared/nas@example.org/Backups", "Shared/nas@example.org/INBOX", SogoObstacles.ForeignFolder)]
    [InlineData("Sharedthings", "Sharedthings/INBOX", SogoObstacles.Folder)]
    public void A_folder_of_somebody_else_is_found_or_named_but_never_taken_for_one_to_make(string known, string wanted, string? obstacle)
    {
        var folders = new Dictionary<FolderId, string>(Context.Folders) { [Folder(30)] = known };
        var made = new SogoConverter(Context with { Folders = folders, ForeignRoots = ["Shared/"] }, Sample.Rules)
            .Convert(new("NAS", IsActive: true, IsAny: true, [new("from", "is", "nas@example.org")], [new("fileinto", wanted)]), 1);
        Assert.Equal((obstacle, obstacle is null ? null : wanted), (made.Obstacle, made.Detail));
        Assert.Equal(obstacle is null ? new MoveToFolderAction(Folder(30), known) : null, made.Rule?.Actions.Single());
    }

    [Fact]
    public void Script_and_settings_tell_the_same()
    {
        var (script, settings) = (ReadScript(), ReadSettings());
        Assert.Equal(["Rechnungen", "Chef ohne Newsletter", "Groß \"und\" \\ seltsam", "Werbung weg", "Muster", "Abweisen", "Weiterleiten", "Gelesen in zwei Ordner", "Aus", "Etikett", "Alles"], settings.Filters.Select(filter => filter.Name));

        // A script knows neither names nor what is switched off.
        var active = settings.Filters.Where(filter => filter.IsActive).ToArray();
        Assert.Equal(active.Select(Describe), script.Filters.Select(Describe));
        Assert.Equal(settings.Forwarding!.Addresses, script.Forwarding!.Addresses);
        Assert.Equal((true, false), (script.Forwarding.KeepsCopy, script.Forwarding.IsFirst));
        Assert.Equal(settings.Reply, script.Reply);
        Assert.Equal(new SogoReply(IsOn: true, "Ich bin im Urlaub.\n.\nBis bald \"Anna\" ${nichts}", "Abwesend: ${subject}", 3, new(2026, 12, 31), new(2027, 1, 14), HasHours: false, DiscardsMail: false), script.Reply);

        static string Describe(SogoFilter filter) => $"{filter.IsAny} {string.Join(',', filter.Tests)} {string.Join(',', filter.Actions)} {filter.Text}";
    }

    [Fact]
    public void Every_filter_becomes_a_rule_that_does_the_same_or_none()
    {
        var rules = ReadSettings().Filters.Select((filter, index) => Converter.Convert(filter, index + 1)).ToDictionary(rule => rule.Name);
        var bills = Assert.IsType<MailRule>(rules["Rechnungen"].Rule);
        Assert.Equal((RuleMatch.Any, true, true), (bills.Match, bills.StopProcessing, bills.Enabled));
        Assert.Equal(["Rechnung"], Assert.IsType<SubjectCondition>(bills.Conditions[0]).Values);
        Assert.Equal(["billing@shop.example"], Assert.IsType<FromCondition>(bills.Conditions[1]).Addresses);
        Assert.Equal([new MoveToFolderAction(Bills, "INBOX/Rechnungen")], bills.Actions);

        // "Not" is an exception. What stays in the inbox anyway needs no action for that.
        var boss = rules["Chef ohne Newsletter"].Rule!;
        Assert.Equal(["@firma.example"], Assert.IsType<SenderAddressCondition>(Assert.Single(boss.Conditions)).Values);
        Assert.Equal(["Newsletter"], Assert.IsType<SubjectCondition>(boss.Exceptions[0]).Values);
        Assert.Equal(("List-Id", "firma"), (Assert.IsType<HeaderCondition>(boss.Exceptions[1]).Name, ((HeaderCondition)boss.Exceptions[1]).Values[0]));
        Assert.Equal([new FlagAction()], boss.Actions);

        var large = rules["Groß \"und\" \\ seltsam"].Rule!;
        Assert.Equal(new SizeCondition(MinBytes: (5000 * 1024) + 1), large.Conditions[0]);
        Assert.Equal([new MoveToFolderAction(Large, "Entwürfe & Größe/Übergroß")], large.Actions);

        Assert.Equal([new DeleteAction()], rules["Werbung weg"].Rule!.Actions);
        Assert.Equal([SogoNotes.ToTrash], rules["Werbung weg"].Notes);
        Assert.Equal(["Gewinn"], Assert.IsType<SubjectCondition>(rules["Werbung weg"].Rule!.Conditions[0]).Values);
        Assert.Equal((null, SogoObstacles.Pattern), (rules["Muster"].Rule, rules["Muster"].Obstacle));
        Assert.Equal((null, SogoObstacles.Reject), (rules["Abweisen"].Rule, rules["Abweisen"].Obstacle));
        Assert.Equal([new CategorizeAction("$label1")], rules["Etikett"].Rule!.Actions);

        // "Not below 1 KiB" begins with 1 KiB.
        var support = rules["Weiterleiten"].Rule!;
        Assert.Equal(new SizeCondition(MinBytes: 1024), support.Conditions[1]);
        Assert.Equal(["team@example.net"], Assert.IsType<RedirectToAction>(Assert.Single(support.Actions)).Recipients);
        Assert.Equal([SogoNotes.Contains], rules["Weiterleiten"].Notes);

        Assert.Equal([new MarkAsReadAction(), new CopyToFolderAction(Builds, "CI"), new MoveToFolderAction(Archive, "Archive")], rules["Gelesen in zwei Ordner"].Rule!.Actions);
        Assert.Equal((SogoObstacles.Folder, "Alt"), (rules["Aus"].Obstacle, rules["Aus"].Detail));
        Assert.Equal([new AllMessagesCondition()], rules["Alles"].Rule!.Conditions);
        Assert.Equal([new CopyToFolderAction(Copies, "Kopien")], rules["Alles"].Rule!.Actions);

        // Nothing of it is refused later, where the rules are written.
        var validated = RuleValidation.Normalize(new([.. rules.Values.Select(rule => rule.Rule).OfType<MailRule>()], IncludePrevious: false), current: null, Sample.Rules, Context);
        Assert.Empty(validated.Issues);
        Assert.True(SieveGenerator.Generate(Sample.Model([.. validated.Value.Rules])).Content.Length > 0);
    }

    [Theory]
    [InlineData("subject", "is", "Exactly", "contains", null)]
    [InlineData("subject", "matches", "Begins*", "contains", null)]
    [InlineData("subject", "matches", "*in the middle*", "", null)]
    [InlineData("subject", "matches", "*one*two*", null, SogoObstacles.Pattern)]
    [InlineData("subject", "matches", "wh?t", null, SogoObstacles.Pattern)]
    [InlineData("subject", "matches", "*a \\* star*", "", null)]
    [InlineData("subject", "regex", "plain", "", null)]
    [InlineData("subject", "regex", "a|b", null, SogoObstacles.Pattern)]
    [InlineData("from", "is", "someone@example.org", "", null)]
    [InlineData("from", "is", "no address", "contains", null)]
    [InlineData("cc", "contains", "team", "", null)]
    [InlineData("body", "contains", "  ", null, SogoObstacles.Unknown)]
    [InlineData("size", "over", "much", null, SogoObstacles.Unknown)]
    [InlineData("size", "contains", "1", null, SogoObstacles.Unknown)]
    [InlineData("header", "contains", "x", null, SogoObstacles.Unknown)]
    [InlineData("colour", "contains", "x", null, SogoObstacles.Unknown)]
    public void What_is_not_the_same_is_named(string field, string operation, string value, string? notes, string? obstacle)
    {
        var rule = Converter.Convert(new("Name", IsActive: true, IsAny: false, [new(field, operation, value)], [new("keep"), new("stop")]), 1);
        Assert.Equal(obstacle, rule.Obstacle);
        Assert.Equal(notes, rule.Rule is null ? null : string.Join(' ', rule.Notes));
        if (rule.Rule is { } made)
        {
            // "Stop here, and leave it": for mail that no later filter shall get.
            Assert.Equal([new MoveToFolderAction(Inbox, "INBOX")], made.Actions);
            Assert.True(made.StopProcessing);
        }
    }

    [Theory]
    [InlineData("$label5", "$label5")]
    [InlineData("Projekt_A", "projekt_a")]
    [InlineData("größe", null)]
    [InlineData("two words", null)]
    [InlineData("a.b", null)]
    [InlineData("\\Deleted", null)]
    [InlineData("deleted", null)]
    [InlineData("not_junk", null)]
    [InlineData("$Forwarded", null)]
    [InlineData("$pinned", null)]
    [InlineData(null, null)]
    public void A_label_becomes_a_category_with_the_same_keyword_or_nothing(string? label, string? category)
    {
        var rule = Converter.Convert(new("x", IsActive: true, IsAny: false, [new("subject", "contains", "a")], [new("addflag", label), new("addflag", label), new("fileinto", "Kopien")]), 1);
        if (category is null)
        {
            Assert.Equal((null, SogoObstacles.Label, label), (rule.Rule, rule.Obstacle, rule.Detail));
            return;
        }

        Assert.Equal([new CategorizeAction(category), new MoveToFolderAction(Copies, "Kopien")], rule.Rule!.Actions);
        Assert.False(SogoConverter.AreSame(rule.Rule, rule.Rule with { Actions = [new CategorizeAction("other"), rule.Rule.Actions[1]] }));
    }

    [Fact]
    public void An_exception_counts_against_all_conditions_so_one_of_several_cannot_be_one()
    {
        SogoFilterTest[] tests = [new("subject", "contains", "a"), new("subject", "contains_not", "b")];
        Assert.Equal(SogoObstacles.AnyNot, Converter.Convert(new("x", IsActive: true, IsAny: true, tests, [new("discard")]), 1).Obstacle);

        // Alone it is the same as "all of these", and a size has another bound instead.
        Assert.IsType<SubjectCondition>(Converter.Convert(new("x", IsActive: true, IsAny: true, tests[1..], [new("discard")]), 1).Rule!.Exceptions[0]);
        Assert.Equal(new SizeCondition(MaxBytes: 2048), Converter.Convert(new("x", IsActive: true, IsAny: true, [tests[0], new("size", "over_not", "2")], [new("discard")]), 1).Rule!.Conditions[1]);
    }

    [Fact]
    public void Keep_puts_a_message_back_that_an_earlier_filter_has_moved()
    {
        SogoFilter moving = new("x", IsActive: true, IsAny: false, [new("subject", "contains", "a")], [new("fileinto", "Kopien")]), keeping = moving with { Actions = [new("addflag", "seen"), new("keep")] };
        Assert.Equal((true, false, false, false), (SogoConverter.Moves(moving), SogoConverter.Moves(keeping), SogoConverter.Moves(moving with { IsActive = false }), SogoConverter.Moves(moving with { Actions = [new("discard"), new("stop")] })));
        Assert.Equal([new MarkAsReadAction()], Converter.Convert(keeping, 2).Rule!.Actions);
        Assert.Equal([new MarkAsReadAction(), new CopyToFolderAction(Inbox, "INBOX")], Converter.Convert(keeping, 2, isMoved: true).Rule!.Actions);
    }

    [Fact]
    public void A_filter_without_its_tests_is_none_for_every_message()
    {
        var settings = SogoSettingsReader.Read(JsonElement.Parse("""{"SOGoSieveFilters":[{"name":"broken","active":1,"match":"all","rules":[],"actions":[{"method":"discard"}]},{"name":"newer","active":1,"match":"some","actions":[{"method":"discard"}]},7]}"""))!;
        Assert.All(settings.Filters, filter => Assert.Equal(SogoObstacles.Unknown, Converter.Convert(filter, 1).Obstacle));
    }

    [Fact]
    public void Redirects_keep_to_the_rules_of_the_operator()
    {
        var converter = new SogoConverter(Context with { RedirectPolicy = new(["example.net"]) }, Sample.Rules);
        SogoFilter Filter(string target) => new("x", IsActive: true, IsAny: false, [new("subject", "contains", "a")], [new("redirect", target)]);
        Assert.Equal([SogoNotes.KeepsCopy], converter.Convert(Filter("me@example.net"), 1).Notes);
        Assert.Equal((SogoObstacles.Target, "me@example.com"), (converter.Convert(Filter("me@example.com"), 1).Obstacle, converter.Convert(Filter("me@example.com"), 1).Detail));
        Assert.Equal(SogoObstacles.Target, converter.Convert(new SogoForwarding(["me@example.com"], KeepsCopy: true, IsFirst: false), [], "x").Obstacle);
    }

    [Fact]
    public void A_forwarding_sends_on_no_more_than_before()
    {
        SogoFilter stopping = new("x", IsActive: true, IsAny: false, [new("subject", "contains", "private")], [new("keep"), new("stop")]), going = stopping with { Actions = [new("keep")] };
        var forwarding = new SogoForwarding(["me@example.net"], KeepsCopy: true, IsFirst: false);
        Assert.Equal(["me@example.net"], Converter.Convert(forwarding, [going], "x").Forwarding!.Addresses);
        Assert.Equal(["me@example.net"], Converter.Convert(forwarding with { IsFirst = true }, [stopping], "x").Forwarding!.Addresses);
        Assert.NotNull(Converter.Convert(forwarding, [stopping with { IsActive = false }], "x").Forwarding);

        // Private mail was kept from it by an earlier filter, and still is.
        var last = Converter.Convert(forwarding, [stopping], "Forwarding").Rule!;
        Assert.Equal("Forwarding", last.Name);
        Assert.Equal([SogoNotes.AsRule], last.Notes);
        Assert.IsType<AllMessagesCondition>(last.Rule!.Conditions[0]);

        // Without a copy nothing would reach the other rules any more.
        Assert.Equal([SogoNotes.AsRule, SogoNotes.KeepsCopy], Converter.Convert(forwarding with { KeepsCopy = false }, [going], "x").Rule!.Notes);
        Assert.False(Converter.Convert(forwarding with { KeepsCopy = false }, [], "x").Forwarding!.KeepCopy);
    }

    [Fact]
    public void A_reply_keeps_its_days_in_the_time_zone_of_the_person()
    {
        var (zone, now) = (DateTimeZoneProviders.Tzdb["Europe/Berlin"], new DateTimeOffset(2027, 1, 1, 12, 0, 0, TimeSpan.Zero));
        var (reply, notes) = SogoConverter.Convert(ReadSettings().Reply!, zone, now);
        Assert.Equal((AutomaticReplyMode.Scheduled, new(2026, 12, 30, 23, 0, 0, TimeSpan.Zero), new(2027, 1, 14, 23, 0, 0, TimeSpan.Zero)), (reply.Mode, reply.Start!.Value, reply.End!.Value));
        Assert.Equal((null, 3, "Ich bin im Urlaub.\n.\nBis bald \"Anna\" ${nichts}"), (reply.Subject, reply.ReplyIntervalDays, reply.Text));
        Assert.Equal([SogoNotes.Subject], notes);

        // What cowlook cannot limit in the same way is not switched on by itself.
        SogoReply always = new(IsOn: true, "Away", "Gone\r\n", 0, null, null, HasHours: false, DiscardsMail: true);
        Assert.Equal((AutomaticReplyMode.AlwaysEnabled, "Gone", 1), (SogoConverter.Convert(always, zone, now).Reply.Mode, SogoConverter.Convert(always, zone, now).Reply.Subject, SogoConverter.Convert(always, zone, now).Reply.ReplyIntervalDays));
        Assert.Equal([SogoNotes.KeepsMail], SogoConverter.Convert(always, zone, now).Notes);
        Assert.Equal((AutomaticReplyMode.Disabled, SogoNotes.Hours), (SogoConverter.Convert(always with { HasHours = true }, zone, now).Reply.Mode, SogoConverter.Convert(always with { HasHours = true }, zone, now).Notes[0]));
        Assert.Equal((AutomaticReplyMode.Disabled, SogoNotes.Off), (SogoConverter.Convert(always with { End = new(2026, 12, 31) }, zone, now).Reply.Mode, SogoConverter.Convert(always with { End = new(2026, 12, 31) }, zone, now).Notes[0]));
        Assert.Equal(AutomaticReplyMode.Disabled, SogoConverter.Convert(always with { IsOn = false }, zone, now).Reply.Mode);
    }

    [Theory]
    [InlineData("redirect \"a@example.net\";\r\nkeep;\r\n", 0, "a@example.net", false)]
    [InlineData("keep;\r\nredirect \"b@example.net\";\r\nredirect \"a@example.net\";\r\nif allof (header :contains \"subject\" \"x\") {\r\n    discard;\r\n}\r\n", 1, "b@example.net a@example.net", true)]
    [InlineData("    fileinto :create \"Kopien\";\r\n    keep;\r\nredirect \"a@example.net\";\r\n", 1, "a@example.net", false)]
    [InlineData("    fileinto \"Kopien\";\r\n    stop;\r\n    discard;\r\n", 2, null, false)]
    [InlineData("keep;\r\nredirect \"a@example.net\";\r\n", 0, "a@example.net", true)]
    [InlineData("    redirect \"a@example.net\";\r\nif allof (header :contains \"subject\" \"x\") {\r\n    redirect \"c@example.net\";\r\n}\r\n", 1, "a@example.net", true)]
    public void Actions_for_every_message_are_told_from_the_forwarding(string script, int filters, string? targets, bool isFirst)
    {
        var settings = ReadScript(script);
        Assert.Equal((filters, targets, isFirst), (settings.Filters.Count, settings.Forwarding is { } found ? string.Join(' ', found.Addresses) : null, settings.Forwarding?.IsFirst ?? false));
    }

    [Theory]
    [InlineData("if header :contains \"subject\" \"x\" { discard; } else { keep; }")]
    [InlineData("if anyof (allof (header :contains \"subject\" \"x\", size :over 1K), size :over 3K) { discard; }")]
    [InlineData("if address :domain :is \"from\" \"example.org\" { discard; }")]
    [InlineData("if header :contains [\"subject\", \"from\"] \"x\" { discard; }")]
    [InlineData("if header :contains \"subject\" [\"x\", \"y\"] { discard; }")]
    [InlineData("if header :contains \"subject\" \"x\" { if size :over 1K { discard; } }")]
    [InlineData("if header :contains \"subject\" \"x\" { fileinto :copy \"Kopien\"; }")]
    [InlineData("if size :over 100 { discard; }")]
    [InlineData("if true { discard; }")]
    [InlineData("include :personal \"other\";")]
    public void What_SOGo_would_not_write_is_shown_and_not_guessed(string command)
    {
        var filters = ReadScript($"require [\"fileinto\"];\n{command}\n").Filters;
        Assert.All(filters, filter => Assert.Equal(SogoObstacles.Unknown, Converter.Convert(filter, 1).Obstacle));
        Assert.StartsWith(filters[0].Text!, command, StringComparison.Ordinal);
    }

    [Fact]
    public void Its_notices_about_new_mail_are_one_entry_and_a_subject_in_the_reply_is_none()
    {
        var notice = ReadScript("if header :matches \"subject\" \"*\" {\r\n  set \"subject\" \"${1}\";\r\n}\r\nset :encodeurl \"body_param\" \"\";\r\nnotify :message \"x: '${subject}'\" \"mailto:me@example.net?body=${body_param}\";\r\n");
        Assert.Equal((SogoObstacles.Notify, "mailto:me@example.net"), (Converter.Convert(Assert.Single(notice.Filters), 1).Obstacle, Converter.Convert(notice.Filters[0], 1).Detail));
        var reply = ReadScript("if header :matches \"Subject\" \"*\" { set \"subject\" \"${1}\"; } vacation :days 7 :subject \"Re: ${subject}\" :addresses [\"a@example.org\"] \"Away\";\r\n");
        Assert.Equal((0, "Away"), (reply.Filters.Count, reply.Reply!.Text));
        Assert.True(ReadScript("if allof ( date :value \"ge\" :zone \"+0100\" \"date\" \"time\" \"18:00:00\" ) { vacation :days 1 :addresses [\"a@example.org\"] \"Away\";\r\n}\r\n").Reply!.HasHours);
        Assert.True(ReadScript("if allof ( currentdate :is \"weekday\" [\"6\", \"0\"] ) { vacation :days 1 :addresses [\"a@example.org\"] \"Away\";\r\ndiscard;\r\n}\r\n").Reply is { HasHours: true, DiscardsMail: true });
    }

    [Theory]
    [InlineData("")]
    [InlineData("{}")]
    [InlineData("if")]
    [InlineData("keep")]
    [InlineData("keep; }")]
    [InlineData("fileinto \"never ends;")]
    [InlineData("reject text:\nno end")]
    [InlineData("/* no end")]
    [InlineData("size 99999999999999999999;")]
    public void What_is_no_script_is_none(string text) => Assert.True(new SogoScriptReader().Read(Encoding.UTF8.GetBytes(text)) is null or { Filters.Count: 0 });

    [Fact]
    public void A_deep_script_ends_the_reading_and_not_the_server() =>
        Assert.Null(new SogoScriptReader().Read(Encoding.UTF8.GetBytes($"{string.Concat(Enumerable.Repeat("if not ", 100_000))} true {{ keep; }}")));

    [Fact]
    public void Of_the_settings_only_signatures_with_a_text_are_taken()
    {
        var settings = ReadSettings();
        Assert.Equal(["sogo@rig.test", "info@rig.test"], settings.Signatures.Select(signature => signature.Address));
        Assert.Equal(("Sonja Gomez", "antwort@rig.test"), (settings.Signatures[0].Name, settings.Signatures[0].ReplyTo));
        Assert.Contains("data:image/png;base64,", settings.Signatures[0].Text, StringComparison.Ordinal);
        Assert.Null(SogoSettingsReader.Read(JsonElement.Parse("""{"something":"else"}""")));
        Assert.Null(SogoSettingsReader.Read(JsonElement.Parse("[1]")));

        // As the store of SOGo has them, and as older versions wrote a forwarding.
        var stored = SogoSettingsReader.Read(JsonElement.Parse("""{"SOGoMailIdentities":[{"email":"a@example.org","signature":"x"},{"email":null,"signature":"y"},3],"Forward":{"enabled":"1","forwardAddress":"b@example.net, c@example.net"}}"""))!;
        Assert.Equal(["a@example.org"], stored.Signatures.Select(signature => signature.Address));
        Assert.Equal(["b@example.net", "c@example.net"], stored.Forwarding!.Addresses);
    }

    [Theory]
    [InlineData("Entw&APw-rfe", "Entwürfe")]
    [InlineData("A &- B", "A & B")]
    [InlineData("Entwürfe", "Entwürfe")]
    public void Folders_are_found_in_the_old_encoding_as_well(string argument, string folder)
    {
        var converter = new SogoConverter(Context with { Folders = new Dictionary<FolderId, string> { [Bills] = folder } }, Sample.Rules);
        Assert.Equal([new MoveToFolderAction(Bills, folder)], converter.Convert(new("x", IsActive: true, IsAny: false, [new("subject", "contains", "a")], [new("fileinto", argument)]), 1).Rule!.Actions);
    }

    [Fact]
    public void A_rule_that_is_there_already_is_recognised()
    {
        MailRule Rule() => Converter.Convert(ReadSettings().Filters[0], 1).Rule!;
        Assert.True(SogoConverter.AreSame(Rule(), Rule() with { Id = RuleId.New(), Name = "Other", Enabled = false }));
        Assert.False(SogoConverter.AreSame(Rule(), Rule() with { StopProcessing = false }));
        Assert.False(SogoConverter.AreSame(Rule(), Rule() with { Conditions = [new SubjectCondition(["Rechnunk"])] }));
    }

    private static SogoSettings ReadScript(string? script = null) => new SogoScriptReader().Read(Encoding.UTF8.GetBytes(script ?? File.ReadAllText(PathOf("sogo.sieve")))) ?? throw new InvalidOperationException("This is no script.");

    private static SogoSettings ReadSettings() => SogoSettingsReader.Read(JsonElement.Parse(File.ReadAllText(PathOf("settings.json"))))!;

    private static string PathOf(string name) => Path.Combine(AppContext.BaseDirectory, "Sogo", name);

    private static FolderId Folder(int number) => new(new Guid(number, 0, 0, new byte[8]));
}
