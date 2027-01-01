using Cowlook.Core.Identifiers;
using Cowlook.Core.Rules;
using Xunit;

namespace Cowlook.Providers.Sieve.Tests;

public sealed class RuleValidationTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 27, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Actions_are_ordered_and_merged()
    {
        var rule = Sample.Rule("  Order  ", new AllMessagesCondition(),
            new MoveToFolderAction(Sample.Newsletters),
            new RedirectToAction(["B@Bücher.example", "c@example.net"]),
            new CopyToFolderAction(Sample.Umlauts, "made up"),
            new CategorizeAction(" $Label1"),
            new FlagAction(),
            new CategorizeAction("travel"),
            new CategorizeAction("$label1"),
            new RedirectToAction(["b@bücher.example", "d@example.net"]),
            new MarkAsReadAction(),
            new CopyToFolderAction(Sample.Umlauts),
            new MarkAsReadAction()) with { Id = default };
        var result = Normalize(rule);
        Assert.Empty(result.Issues);
        var normalized = Assert.Single(result.Value.Rules);
        Assert.NotEqual(default, normalized.Id);
        Assert.Equal("Order", normalized.Name);
        Assert.Collection(normalized.Actions,
            action => Assert.IsType<MarkAsReadAction>(action),
            action => Assert.IsType<FlagAction>(action),
            action => Assert.Equal(new CategorizeAction("$label1"), action),
            action => Assert.Equal(new CategorizeAction("travel"), action),
            action => Assert.Equal(new CopyToFolderAction(Sample.Umlauts, "Entwürfe/Größe & Maß 日本"), action),
            action => Assert.Equal(["B@xn--bcher-kva.example", "c@example.net", "d@example.net"], Assert.IsType<RedirectToAction>(action).Recipients),
            action => Assert.Equal(new MoveToFolderAction(Sample.Newsletters, "Newsletters"), action));
    }

    [Fact]
    public void Moving_to_trash_or_junk_means_deleting_or_marking_as_junk()
    {
        Assert.Equal([new DeleteAction()], Actions(new MoveToFolderAction(Sample.Trash), new DeleteAction()));
        Assert.Equal([new MarkAsJunkAction()], Actions(new MoveToFolderAction(Sample.Junk)));
    }

    [Fact]
    public void Empty_and_repeated_values_disappear_but_letters_with_accents_stay_different()
    {
        var result = Normalize(Sample.Rule("r", new SubjectCondition(["", "  ", "Ä", "ä", "Ä", "re: "]), new FlagAction()));
        Assert.Empty(result.Issues);
        Assert.Equal(["Ä", "ä", "re: "], Assert.IsType<SubjectCondition>(result.Value.Rules[0].Conditions[0]).Values);
    }

    [Theory]
    [MemberData(nameof(Defects))]
    public void Every_defect_is_named_where_it_is(MailRule rule, string path, string code)
    {
        var issue = Assert.Single(Normalize(rule).Issues);
        Assert.Equal((path, code, 0), (issue.Pointer, issue.Code, issue.ItemIndex));
        Assert.Equal(rule.Id, issue.ItemId);
    }

    public static TheoryData<MailRule, string, string> Defects
    {
        get
        {
            var all = new AllMessagesCondition();
            var flag = new FlagAction();
            var rule = Sample.Rule("r", all, flag);
            RuleCondition subject = new SubjectCondition(["x"]);
            return new()
            {
                { rule with { Name = " " }, "/name", FilterIssueCodes.Required },
                { rule with { Actions = [flag, new CategorizeAction(null!)] }, "/actions/1/category", FilterIssueCodes.Required },
                { rule with { Actions = [new CategorizeAction("two words")] }, "/actions/0/category", FilterIssueCodes.InvalidValue },
                { rule with { Actions = [new CategorizeAction("\\seen")] }, "/actions/0/category", FilterIssueCodes.InvalidValue },
                { rule with { Actions = [new CategorizeAction(new string('a', 41))] }, "/actions/0/category", FilterIssueCodes.InvalidValue },
                { rule with { Name = new string('x', 256) }, "/name", FilterIssueCodes.TooLong },
                { rule with { Name = "a\nb" }, "/name", FilterIssueCodes.InvalidCharacter },
                { rule with { Match = (RuleMatch)7 }, "/match", FilterIssueCodes.InvalidValue },
                { rule with { Conditions = [] }, "/conditions", FilterIssueCodes.Required },
                { rule with { Conditions = [null!] }, "/conditions/0", FilterIssueCodes.Required },
                { rule with { Conditions = [subject, all] }, "/conditions/1", FilterIssueCodes.ExclusiveCondition },
                { rule with { Exceptions = [all] }, "/exceptions/0", FilterIssueCodes.ExclusiveCondition },
                { rule with { Conditions = [.. Enumerable.Repeat(subject, 51)] }, "/conditions", FilterIssueCodes.TooMany },
                { rule with { Exceptions = [.. Enumerable.Repeat(subject, 51)] }, "/exceptions", FilterIssueCodes.TooMany },
                { rule with { Actions = [] }, "/actions", FilterIssueCodes.Required },
                { rule with { Actions = [.. Enumerable.Repeat(flag, 21)] }, "/actions", FilterIssueCodes.TooMany },
                { rule with { Actions = [null!] }, "/actions/0", FilterIssueCodes.Required },
                { rule with { Actions = [flag, new DeleteAction(), new MarkAsJunkAction()] }, "/actions/2", FilterIssueCodes.SeveralFinalActions },
                { rule with { Actions = [new MoveToFolderAction(FolderId.New(), "Newsletters")] }, "/actions/0/folderId", FilterIssueCodes.FolderNotFound },
                { rule with { Actions = [new CopyToFolderAction(default)] }, "/actions/0/folderId", FilterIssueCodes.FolderNotFound },
                { rule with { Actions = [new RedirectToAction([])] }, "/actions/0/recipients", FilterIssueCodes.Required },
                { rule with { Actions = [new RedirectToAction(["b@example.net", "nobody"])] }, "/actions/0/recipients/1", FilterIssueCodes.InvalidAddress },
                { rule with { Actions = [new RedirectToAction(["", "Anna@example.org"])] }, "/actions/0/recipients/1", FilterIssueCodes.OwnAddress },
                { rule with { Actions = [new RedirectToAction(["anna+tag@example.org"])] }, "/actions/0/recipients/0", FilterIssueCodes.OwnAddress },
                { rule with { Actions = [new RedirectToAction([.. Enumerable.Range(0, 11).Select(n => $"a{n}@example.net")])] }, "/actions/0/recipients", FilterIssueCodes.TooMany },
                { rule with { Conditions = [new FromCondition(["a@example.net", "\"a b\"@example.net"])] }, "/conditions/0/addresses/1", FilterIssueCodes.InvalidAddress },
                { rule with { Conditions = [new ToCondition(["a@[127.0.0.1]"])] }, "/conditions/0/addresses/0", FilterIssueCodes.InvalidAddress },
                { rule with { Conditions = [new SubjectCondition([" "])] }, "/conditions/0/values", FilterIssueCodes.Required },
                { rule with { Conditions = [new BodyCondition(["a", "b\0"])] }, "/conditions/0/values/1", FilterIssueCodes.InvalidCharacter },
                { rule with { Conditions = [new BodyCondition([new string('x', 1001)])] }, "/conditions/0/values/0", FilterIssueCodes.TooLong },
                { rule with { Conditions = [new BodyCondition([.. Enumerable.Range(0, 101).Select(n => $"{n}")])] }, "/conditions/0/values", FilterIssueCodes.TooMany },
                { rule with { Conditions = [new HeaderCondition("X Spam", ["x"])] }, "/conditions/0/name", FilterIssueCodes.InvalidHeaderName },
                { rule with { Conditions = [new HeaderCondition(null!, ["x"])] }, "/conditions/0/name", FilterIssueCodes.InvalidHeaderName },
                { rule with { Conditions = [new SizeCondition()] }, "/conditions/0", FilterIssueCodes.Required },
                { rule with { Conditions = [new SizeCondition(0)] }, "/conditions/0/minBytes", FilterIssueCodes.OutOfRange },
                { rule with { Conditions = [new SizeCondition(5, 4)] }, "/conditions/0/maxBytes", FilterIssueCodes.OutOfRange },
                { rule with { Conditions = [new SizeCondition(MaxBytes: long.MaxValue)] }, "/conditions/0/maxBytes", FilterIssueCodes.OutOfRange },
                { rule with { Conditions = [new RecipientIsMeCondition((RecipientScope)9)] }, "/conditions/0/scope", FilterIssueCodes.InvalidValue }
            };
        }
    }

    [Fact]
    public void Ids_are_unique_and_rules_are_limited()
    {
        var rule = Sample.Rule("r", new AllMessagesCondition(), new FlagAction());
        Assert.Equal((FilterIssueCodes.DuplicateId, 1), (Assert.Single(Normalize(rule, rule).Issues) is var issue ? (issue.Code, issue.ItemIndex) : default));
        var many = Enumerable.Range(0, 501).Select(_ => rule with { Id = default }).ToArray();
        var limit = Assert.Single(Normalize(many).Issues);
        Assert.Equal((FilterIssueCodes.TooMany, FilterError.LimitExceeded, null), (limit.Code, limit.Error, limit.ItemIndex));
    }

    [Fact]
    public void Only_what_the_server_supports_is_accepted()
    {
        var plain = SieveCapabilityMap.Rules(new() { Extensions = new HashSet<string> { "fileinto" } });
        Assert.Equal(["delete", "markAsJunk", "moveToFolder"], plain.Actions.Order());
        Assert.Equal(["all", "from", "header", "recipientAddress", "senderAddress", "size", "subject", "to"], plain.Conditions.Order());
        var result = RuleValidation.Normalize(
            new RuleSet([Sample.Rule("r", new BodyCondition(["x"]), new FlagAction(), new DeleteAction())], false), null, plain, Sample.Context);
        Assert.Equal(["/conditions/0", "/actions/0"], result.Issues.Select(issue => issue.Pointer));
        Assert.All(result.Issues, issue => Assert.Equal(FilterError.Unsupported, issue.Error));
    }

    [Fact]
    public void Redirects_follow_the_policy_of_the_operator()
    {
        var context = Sample.Context with { RedirectPolicy = new RedirectPolicy(["partner.example"]) };
        var rule = Sample.Rule("r", new AllMessagesCondition(), new RedirectToAction(["a@partner.example", "b@sub.partner.example", "colleague@example.org", "c@other.example"]));
        var result = RuleValidation.Normalize(new RuleSet([rule], false), null, Sample.Rules, context);
        Assert.Equal(["/actions/0/recipients/1", "/actions/0/recipients/3"], result.Issues.Select(issue => issue.Pointer));
        Assert.All(result.Issues, issue => Assert.Equal(FilterError.PolicyViolation, issue.Error));

        // What was allowed when it was set stays, but nothing brings it back once it was off.
        var stored = new RuleSet([rule], false);
        Assert.Empty(RuleValidation.Normalize(new RuleSet([rule with { Name = "new name" }], false), stored, Sample.Rules, context).Issues);
        Assert.Empty(RuleValidation.Normalize(new RuleSet([rule with { Enabled = false }], false), stored, Sample.Rules, context).Issues);
        var disabled = new RuleSet([rule with { Enabled = false }], false);
        Assert.Empty(RuleValidation.Normalize(disabled, disabled, Sample.Rules, context).Issues);
        Assert.Equal(2, RuleValidation.Normalize(stored, disabled, Sample.Rules, context).Issues.Count);
    }

    [Fact]
    public void A_deleted_folder_does_not_block_changes_of_other_rules()
    {
        var broken = Sample.Rule("broken", new AllMessagesCondition(), new MoveToFolderAction(FolderId.New(), "Gone"));
        var stored = new RuleSet([broken], false);
        var other = Sample.Rule("other", new AllMessagesCondition(), new DeleteAction());
        var result = RuleValidation.Normalize(new RuleSet([other, broken], false), stored, Sample.Rules, Sample.Context);
        Assert.Empty(result.Issues);
        Assert.Equal(broken.Actions, result.Value.Rules[1].Actions);

        var moved = broken with { Actions = [new MoveToFolderAction(FolderId.New(), "Gone")] };
        Assert.Equal(FilterIssueCodes.FolderNotFound,
            Assert.Single(RuleValidation.Normalize(new RuleSet([moved], false), stored, Sample.Rules, Sample.Context).Issues).Code);
    }

    [Theory]
    [InlineData(" Anna.Schmidt@EXAMPLE.org ", "Anna.Schmidt@example.org")]
    [InlineData("a@bücher.example", "a@xn--bcher-kva.example")]
    [InlineData("a@Bu\u0308cher.example", "a@xn--bcher-kva.example")]
    [InlineData("o'neil+x@example.org", "o'neil+x@example.org")]
    [InlineData("jörg@example.org", null)]
    [InlineData("a@b@example.org", null)]
    [InlineData(".a@example.org", null)]
    [InlineData("a..b@example.org", null)]
    [InlineData("a@example.org.", null)]
    [InlineData("a@exa mple.org", null)]
    [InlineData("a@-example.org", null)]
    [InlineData("Anna <a@example.org>", null)]
    [InlineData("@example.org", null)]
    [InlineData("a@", null)]
    [InlineData("a${b}@example.org", null)]
    [InlineData("a\r\nb@example.org", null)]
    public void Addresses_have_one_form(string text, string? expected)
    {
        Assert.Equal(expected is not null, MailAddressSyntax.TryNormalize(text, out var address));
        Assert.Equal(expected ?? address, address);
    }

    [Fact]
    public void An_automatic_reply_is_cleaned_and_checked()
    {
        var reply = new AutomaticReply
        {
            Mode = AutomaticReplyMode.Scheduled,
            Start = Now.AddMilliseconds(1500).ToOffset(TimeSpan.FromHours(2)),
            Subject = "  ",
            Text = "one\r\ntwo\rthree",
            ExternalText = " \r\n"
        };
        var result = MailboxSettingsValidation.Normalize(reply, null, Sample.Settings, Now);
        Assert.Empty(result.Issues);
        Assert.Equal(("one\ntwo\nthree", null, null, Now.AddSeconds(1)), (result.Value.Text, result.Value.Subject, result.Value.ExternalText, result.Value.Start!.Value));
        Assert.Equal(TimeSpan.Zero, result.Value.Start.Value.Offset);
    }

    [Theory]
    [MemberData(nameof(ReplyDefects))]
    public void Defects_of_an_automatic_reply_are_named(AutomaticReply reply, string path, string code)
    {
        var issue = Assert.Single(MailboxSettingsValidation.Normalize(reply, null, Sample.Settings, Now).Issues);
        Assert.Equal((path, code, null), (issue.Pointer, issue.Code, issue.ItemIndex));
    }

    public static TheoryData<AutomaticReply, string, string> ReplyDefects
    {
        get
        {
            var on = new AutomaticReply { Mode = AutomaticReplyMode.AlwaysEnabled, Text = "x" };
            var period = on with { Mode = AutomaticReplyMode.Scheduled };
            return new()
            {
                { on with { Text = " " }, "/text", FilterIssueCodes.Required },
                { on with { Text = "\0" }, "/text", FilterIssueCodes.InvalidCharacter },
                { on with { Text = new string('ä', 33_000) }, "/text", FilterIssueCodes.TooLong },
                { on with { ExternalText = "\a" }, "/externalText", FilterIssueCodes.InvalidCharacter },
                { on with { Subject = "a\nb" }, "/subject", FilterIssueCodes.InvalidCharacter },
                { on with { Subject = new string('x', 256) }, "/subject", FilterIssueCodes.TooLong },
                { on with { ReplyIntervalDays = 0 }, "/replyIntervalDays", FilterIssueCodes.OutOfRange },
                { on with { ReplyIntervalDays = 31 }, "/replyIntervalDays", FilterIssueCodes.OutOfRange },
                { on with { ExternalAudience = (ReplyAudience)5 }, "/externalAudience", FilterIssueCodes.InvalidValue },
                { period, "/start", FilterIssueCodes.Required },
                { period with { Start = Now, End = Now }, "/end", FilterIssueCodes.OutOfRange },
                { period with { End = Now }, "/end", FilterIssueCodes.PeriodEnded }
            };
        }
    }

    [Fact]
    public void A_reply_whose_period_ended_can_be_saved_again()
    {
        var ended = new AutomaticReply { Mode = AutomaticReplyMode.Scheduled, Text = "x", End = Now.AddDays(-1) };
        Assert.Empty(MailboxSettingsValidation.Normalize(ended with { Text = "y" }, ended, Sample.Settings, Now).Issues);
        Assert.NotEmpty(MailboxSettingsValidation.Normalize(ended, ended with { Mode = AutomaticReplyMode.Disabled }, Sample.Settings, Now).Issues);
        Assert.Equal(AutomaticReplyStatus.Ended, ended.GetStatus(Now));
        Assert.Equal(AutomaticReplyStatus.Active, ended.GetStatus(Now.AddDays(-2)));
        Assert.Equal(AutomaticReplyStatus.Scheduled, (ended with { Start = Now.AddDays(1), End = null }).GetStatus(Now));
        Assert.Equal(AutomaticReplyStatus.Active, (ended with { Start = Now, End = null }).GetStatus(Now));
        Assert.Equal(AutomaticReplyStatus.Off, AutomaticReply.Off.GetStatus(Now));
    }

    [Fact]
    public void Forwarding_is_checked_like_a_redirect()
    {
        var context = Sample.Context with { RedirectPolicy = new RedirectPolicy([]) };
        Assert.Equal(["/addresses"], Issues(new MailForwarding(true, []), context));
        Assert.Equal(["/addresses/0", "/addresses/1", "/addresses/2"], Issues(new MailForwarding(true, ["bad", "anna@example.org", "a@other.example"]), context));
        Assert.Equal(["/addresses"], Issues(new MailForwarding(true, [.. Enumerable.Range(0, 11).Select(n => $"a{n}@example.org")]), context));
        Assert.Empty(Issues(new MailForwarding(false, []), context));
        Assert.Empty(Issues(new MailForwarding(true, ["colleague@example.org"]), context));

        static IEnumerable<string> Issues(MailForwarding forwarding, FilterContext context) =>
            MailboxSettingsValidation.Normalize(forwarding, null, Sample.Settings, context).Issues.Select(issue => issue.Pointer);
    }

    [Fact]
    public void Formatting_counts_only_with_a_text_and_has_a_limit_of_its_own()
    {
        var reply = new AutomaticReply { Mode = AutomaticReplyMode.AlwaysEnabled, Text = "Away", Html = "<b>Away</b>\r\n", ExternalText = " ", ExternalHtml = "<br>" };
        var result = MailboxSettingsValidation.Normalize(reply, null, Sample.Settings, Now);
        Assert.Empty(result.Issues);
        Assert.Equal(("<b>Away</b>\n", null, null), (result.Value.Html, result.Value.ExternalText, result.Value.ExternalHtml));
        Assert.Equal(["/text"], MailboxSettingsValidation.Normalize(reply with { Text = "" }, null, Sample.Settings, Now).Issues.Select(issue => issue.Pointer));
        Assert.Equal(["/html"], MailboxSettingsValidation.Normalize(reply with { Html = new string('x', FilterLimits.MaxReplyBytes + 1) }, null, Sample.Settings, Now).Issues.Select(issue => issue.Pointer));
    }

    private static Validated<RuleSet> Normalize(params IReadOnlyList<MailRule> rules) =>
        RuleValidation.Normalize(new RuleSet(rules, IncludePrevious: false), current: null, Sample.Rules, Sample.Context);

    private static IReadOnlyList<RuleAction> Actions(params IReadOnlyList<RuleAction> actions)
    {
        var result = Normalize(Sample.Rule("r", new AllMessagesCondition(), actions));
        Assert.Empty(result.Issues);
        return result.Value.Rules[0].Actions;
    }
}
