using System.Text;
using System.Text.RegularExpressions;
using Cowlook.Core.Rules;
using Cowlook.Providers.Sieve.Script;
using Xunit;

namespace Cowlook.Providers.Sieve.Tests;

public sealed partial class ScriptTests
{
    private const int RoundTrips = 10_000;

    [Fact]
    public void The_whole_script_looks_as_documented()
    {
        var rule = Sample.Rule("Newsletters", new FromCondition(["news@example.org"]),
            new MarkAsReadAction(), new MoveToFolderAction(Sample.Newsletters, "Newsletters")) with
        {
            Id = new RuleId(Guid.Parse("0193e3a2-7c1e-7b4f-9a55-2f6c1d0e8b11")),
            Conditions = [new FromCondition(["news@example.org"]), new SubjectCondition(["[list]", "digest"]), new SizeCondition(MinBytes: 102400)],
            Exceptions = [new RecipientIsMeCondition(RecipientScope.To)]
        };
        var reply = new AutomaticReply
        {
            Mode = AutomaticReplyMode.Scheduled,
            Start = new(2026, 12, 24, 8, 0, 0, TimeSpan.FromHours(1)),
            End = new(2027, 1, 4, 7, 0, 0, TimeSpan.Zero),
            Subject = "Out of office",
            Text = "I am away until 4 January."
        };
        var script = SieveGenerator.Generate(Sample.Model(rule) with
        {
            Reply = new ScriptReply(reply, 3, new ReplySender("anna@example.org", "Anna Schmidt")),
            Forwarding = new MailForwarding(Enabled: true, ["anna@private.example"]),
            Previous = new ScriptPrevious("sogo", Enabled: true)
        });
        Assert.Equal("""
            # cowlook:script {"v":1}
            # cowlook:guard {"header":"X-Spam-Flag","value":"YES"}
            # cowlook:own {"addresses":["a.schmidt@example.org","anna@example.org"],"domains":[],"delimiter":"+"}
            # cowlook:folders {"trash":"Trash","junk":"Junk"}
            # cowlook:autoReply {"reply":{"mode":"scheduled","start":"2026-12-24T08:00:00+01:00","end":"2027-01-04T07:00:00+00:00","subject":"Out of office","text":"I am away until 4 January.","externalAudience":"all","replyIntervalDays":7},"number":3,"from":{"address":"anna@example.org","name":"Anna Schmidt"}}
            # cowlook:forwarding {"enabled":true,"addresses":["anna@private.example"],"keepCopy":true}
            # cowlook:rule {"id":"0193e3a2-7c1e-7b4f-9a55-2f6c1d0e8b11","name":"Newsletters","enabled":true,"match":"all","conditions":[{"type":"from","addresses":["news@example.org"]},{"type":"subject","values":["[list]","digest"]},{"type":"size","minBytes":102400}],"exceptions":[{"type":"recipientIsMe","scope":"to"}],"actions":[{"type":"markAsRead"},{"type":"moveToFolder","folderId":"0193e2b0-0000-7000-8000-000000000001","folderPath":"Newsletters"}],"stopProcessing":true}
            # cowlook:previous {"name":"sogo","enabled":true}
            # cowlook:end sha256:DIGEST
            # Managed by cowlook. Changes made here by hand are reported to the user and not kept.
            require ["fileinto", "copy", "imap4flags", "variables", "relational", "date", "vacation", "include"];

            if header :contains "X-Spam-Flag" "YES" { stop; }

            if anyof (address :is :all "to" ["a.schmidt@example.org", "anna@example.org"],
                      address :matches :all "to" ["a.schmidt+*@example.org", "anna+*@example.org"]) { set "cl_me_to" "1"; }
            if anyof (address :is :all "cc" ["a.schmidt@example.org", "anna@example.org"],
                      address :matches :all "cc" ["a.schmidt+*@example.org", "anna+*@example.org"]) { set "cl_me_cc" "1"; }

            if allof (currentdate :zone "+0000" :value "ge" "iso8601" "2026-12-24T07:00:00+00:00",
                      currentdate :zone "+0000" :value "lt" "iso8601" "2027-01-04T07:00:00+00:00",
                      not exists ["list-id", "list-unsubscribe", "list-post"],
                      not header :contains "auto-submitted" ["auto-replied", "auto-generated", "auto-notified"],
                      not header :is "precedence" ["bulk", "list", "junk"]) {
              vacation :days 7 :handle "cowlook-3"
                       :subject "Out of office"
                       :from "\"Anna Schmidt\" <anna@example.org>"
                       :addresses ["a.schmidt@example.org", "anna@example.org"]
                       "I am away until 4 January.";
            }

            redirect :copy "anna@private.example";

            # rule:[Newsletters]
            if allof (address :is :all "from" ["news@example.org"],
                      header :contains "subject" ["[list]", "digest"],
                      size :over 102399,
                      not string :is "${cl_me_to}" "1") {
              addflag "\\Seen";
              fileinto "Newsletters";
              stop;
            }

            include :personal :optional "sogo";

            """, Digest().Replace(script.Text(), "sha256:DIGEST"), ignoreLineEndingDifferences: true);
        Assert.DoesNotMatch(@"(?<!\r)\n", script.Text());
    }

    [Theory]
    [MemberData(nameof(EveryCondition))]
    public void Every_condition_has_its_test(RuleCondition condition, string expected) =>
        Assert.Contains($"if {expected} {{", SieveGenerator.Generate(Sample.Model(Sample.Rule("r", condition, new FlagAction()))).Code(), StringComparison.Ordinal);

    public static TheoryData<RuleCondition, string> EveryCondition => new()
    {
        { new FromCondition(["a@example.org"]), "address :is :all \"from\" [\"a@example.org\"]" },
        { new ToCondition(["a@example.org", "b@example.org"]), "address :is :all [\"to\", \"cc\"] [\"a@example.org\", \"b@example.org\"]" },
        { new SubjectCondition(["x"]), "header :contains \"subject\" [\"x\"]" },
        { new SenderAddressCondition(["x"]), "address :contains :all \"from\" [\"x\"]" },
        { new RecipientAddressCondition(["x"]), "address :contains :all [\"to\", \"cc\"] [\"x\"]" },
        { new HasAttachmentCondition(), "header :mime :anychild :contains \"Content-Disposition\" \"attachment\"" },
        { new SizeCondition(1), "size :over 0" },
        { new SizeCondition(MaxBytes: 10), "size :under 11" },
        { new SizeCondition(5, 10), "allof (size :over 4,\r\n          size :under 11)" },
        { new AllMessagesCondition(), "true" },
        { new RecipientIsMeCondition(RecipientScope.To), "string :is \"${cl_me_to}\" \"1\"" },
        { new RecipientIsMeCondition(RecipientScope.Cc), "string :is \"${cl_me_cc}\" \"1\"" },
        { new RecipientIsMeCondition(RecipientScope.NotTo), "string :is \"${cl_me_to}\" \"\"" },
        { new RecipientIsMeCondition(RecipientScope.ToOrCc), "anyof (string :is \"${cl_me_to}\" \"1\",\r\n          string :is \"${cl_me_cc}\" \"1\")" },
        {
            new RecipientIsMeCondition(RecipientScope.Only),
            "allof (string :is \"${cl_me_to}\" \"1\",\r\n          address :count \"eq\" :comparator \"i;ascii-numeric\" [\"to\", \"cc\"] \"1\")"
        },
        { new BodyCondition(["x"]), "body :text :contains [\"x\"]" },
        { new SubjectOrBodyCondition(["x"]), "anyof (header :contains \"subject\" [\"x\"],\r\n          body :text :contains [\"x\"])" },
        { new HeaderCondition("List-Id", ["x"]), "header :contains \"List-Id\" [\"x\"]" }
    };

    [Theory]
    [MemberData(nameof(EveryAction))]
    public void Every_action_has_its_command(RuleAction action, string expected)
    {
        var rule = Sample.Rule("r", new AllMessagesCondition(), action);
        Assert.EndsWith($"if true {{\r\n  {expected}\r\n  stop;\r\n}}\r\n", SieveGenerator.Generate(Sample.Model(rule)).Text(), StringComparison.Ordinal);
        Assert.EndsWith($"if true {{\r\n  {expected}\r\n}}\r\n",
            SieveGenerator.Generate(Sample.Model(rule with { StopProcessing = false })).Text(), StringComparison.Ordinal);
    }

    public static TheoryData<RuleAction, string> EveryAction => new()
    {
        { new MarkAsReadAction(), "addflag \"\\\\Seen\";" },
        { new FlagAction(), "addflag \"\\\\Flagged\";" },
        { new CategorizeAction("$label1"), "addflag \"$label1\";" },
        { new CopyToFolderAction(Sample.Umlauts, "Entwürfe/Größe"), "fileinto :copy \"Entwürfe/Größe\";" },
        { new MoveToFolderAction(Sample.Umlauts, "Entwürfe/Größe"), "fileinto \"Entwürfe/Größe\";" },
        { new RedirectToAction(["a@example.net", "b@example.net"]), "redirect :copy \"a@example.net\";\r\n  redirect :copy \"b@example.net\";" },
        { new DeleteAction(), "fileinto \"Trash\";" },
        { new MarkAsJunkAction(), "fileinto \"Junk\";" }
    };

    [Theory]
    [InlineData(null)]
    [InlineData("$")]
    [InlineData("Upper")]
    [InlineData("\\Deleted")]
    [InlineData("a\"; discard; #")]
    public void A_category_is_a_keyword_and_never_code(string? keyword) =>
        Assert.Throws<InvalidModelException>(() => SieveGenerator.Generate(Sample.Model(Sample.Rule("r", new AllMessagesCondition(), new CategorizeAction(keyword!)))));

    [Fact]
    public void Exceptions_are_alternatives_whatever_the_conditions_are()
    {
        var rule = Sample.Rule("r", new AllMessagesCondition(), new FlagAction()) with
        {
            Conditions = [new SubjectCondition(["a"]), new SubjectCondition(["b"])],
            Exceptions = [new HasAttachmentCondition(), new SubjectOrBodyCondition(["c"])],
            Match = RuleMatch.Any
        };
        Assert.Contains("""
            if allof (anyof (header :contains "subject" ["a"],
                             header :contains "subject" ["b"]),
                      not header :mime :anychild :contains "Content-Disposition" "attachment",
                      not anyof (header :contains "subject" ["c"],
                                 body :text :contains ["c"])) {
            """.ReplaceLineEndings("\r\n"), SieveGenerator.Generate(Sample.Model(rule)).Code(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_script_contains_only_what_is_switched_on()
    {
        var rule = Sample.Rule("Off", new RecipientIsMeCondition(RecipientScope.Only), new RedirectToAction(["a@example.net"])) with { Enabled = false };
        var script = SieveGenerator.Generate(Sample.Model(rule) with
        {
            Forwarding = new MailForwarding(Enabled: false, ["b@example.net"]),
            Reply = new ScriptReply(AutomaticReply.Off with { Text = "Away" }, 1, new ReplySender("anna@example.org")),
            Previous = new ScriptPrevious("sogo", Enabled: false)
        });
        Assert.Empty(script.Extensions);
        Assert.Empty(script.Parts);
        Assert.EndsWith("not kept.\r\n\r\nif header :contains \"X-Spam-Flag\" \"YES\" { stop; }\r\n", script.Text(), StringComparison.Ordinal);
    }

    [Fact]
    public void Forwarding_without_a_copy_ends_the_script_before_the_rules()
    {
        var code = SieveGenerator.Generate(Sample.Model(Sample.Rule("r", new AllMessagesCondition(), new FlagAction())) with
        {
            Forwarding = new MailForwarding(Enabled: true, ["b@example.net", "c@example.net"], KeepCopy: false)
        }).Code();
        Assert.Contains("redirect \"b@example.net\";\r\nredirect \"c@example.net\";\r\nstop;\r\n\r\n# rule:[r]", code, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(ReplyAudience.None, "Away outside", "not header :is \"precedence\" [\"bulk\", \"list\", \"junk\"],\r\n          allof (address :is :domain \"from\" [\"example.org\"],", 1)]
    [InlineData(ReplyAudience.All, "Away outside", "  if allof (address :is :domain \"from\" [\"example.org\"],\r\n            envelope :is :domain \"from\" [\"example.org\"]) {", 2)]
    [InlineData(ReplyAudience.All, null, "not header :is \"precedence\" [\"bulk\", \"list\", \"junk\"]) {", 1)]
    public void Senders_outside_get_another_text_or_none(ReplyAudience audience, string? external, string expected, int replies)
    {
        var script = SieveGenerator.Generate(WithReply(new AutomaticReply
        {
            Mode = AutomaticReplyMode.AlwaysEnabled,
            Text = "Away inside",
            ExternalAudience = audience,
            ExternalText = external
        }));
        var code = script.Code();
        Assert.Contains(expected, code, StringComparison.Ordinal);
        Assert.Equal(replies, Regex.Count(code, "vacation :days 7 :handle \"cowlook-5x?\""));
        Assert.Equal(replies == 2, code.Contains("\"Away outside\"", StringComparison.Ordinal));
        Assert.DoesNotContain("currentdate", code, StringComparison.Ordinal);
        Assert.Equal(external is not null, script.Extensions.Contains("envelope"));
    }

    [Theory]
    [InlineData("2026-03-29T01:30:00+01:00", null, "\"ge\" \"iso8601\" \"2026-03-29T00:30:00+00:00\"")]
    [InlineData(null, "2026-10-25T02:30:00+02:00", "\"lt\" \"iso8601\" \"2026-10-25T00:30:00+00:00\"")]
    [InlineData("2026-12-31T23:30:00-05:00", null, "\"ge\" \"iso8601\" \"2027-01-01T04:30:00+00:00\"")]
    [InlineData(null, "2027-01-01T00:00:00+14:00", "\"lt\" \"iso8601\" \"2026-12-31T10:00:00+00:00\"")]
    public void A_period_is_compared_in_utc_and_may_be_open(string? start, string? end, string expected)
    {
        var code = SieveGenerator.Generate(WithReply(new AutomaticReply
        {
            Mode = AutomaticReplyMode.Scheduled,
            Text = "Away",
            Start = start is null ? null : DateTimeOffset.Parse(start, System.Globalization.CultureInfo.InvariantCulture),
            End = end is null ? null : DateTimeOffset.Parse(end, System.Globalization.CultureInfo.InvariantCulture)
        })).Code();
        Assert.Contains(expected, code, StringComparison.Ordinal);
        Assert.Equal(1, Regex.Count(code, "currentdate"));
    }

    [Theory]
    [InlineData("Anna Schmidt", "\"Anna Schmidt\" <a@example.org>")]
    [InlineData("Müller, Jörg", "=?utf-8?B?TcO8bGxlciwgSsO2cmc=?= <a@example.org>")]
    [InlineData("say \"hi\" \\o/", "\"say \\\"hi\\\" \\\\o/\" <a@example.org>")]
    [InlineData("=?utf-8?Q?fake?=", "=?utf-8?B?PT91dGYtOD9RP2Zha2U/PQ==?= <a@example.org>")]
    [InlineData(null, "a@example.org")]
    public void The_name_of_the_sender_is_encoded_before_the_server_can_break_it(string? name, string expected) =>
        Assert.Equal(expected, MailboxHeader.Format(new ReplySender("a@example.org", name)));

    [Fact]
    public void A_long_name_becomes_several_whole_words()
    {
        var name = string.Concat(Enumerable.Repeat("日本😀ä", 30));
        var words = MailboxHeader.Format(new ReplySender("a@example.org", name))[..^" <a@example.org>".Length].Split(' ');
        Assert.All(words, word => Assert.InRange(word.Length, 13, 75));
        Assert.Equal(name, string.Concat(words.Select(word => Encoding.UTF8.GetString(Convert.FromBase64String(word[10..^2])))));
    }

    [Fact]
    public void The_line_of_an_error_leads_to_its_rule()
    {
        var first = Sample.Rule("One", new AllMessagesCondition(), new FlagAction());
        var second = Sample.Rule("Two", new SizeCondition(1, 2), new DeleteAction());
        var off = first with { Id = RuleId.New(), Enabled = false };
        var script = SieveGenerator.Generate(Sample.Model(first, off, second));
        var lines = script.Text().Split("\r\n");
        Assert.Equal(first.Id, script.RuleAt(Array.IndexOf(lines, "# rule:[One]") + 1));
        Assert.Equal(second.Id, script.RuleAt(Array.IndexOf(lines, "          size :under 3) {") + 1));
        Assert.Equal(second.Id, script.RuleAt(lines.Length - 1));
        Assert.Null(script.RuleAt(1));
        Assert.Null(script.RuleAt(lines.Length));
    }

    [Fact]
    public void Everything_that_is_written_is_read_back()
    {
        var models = new RandomModels(seed: 301);
        for (var run = 0; run < RoundTrips; run++)
        {
            var model = models.Next();
            var script = SieveGenerator.Generate(model).Content;
            var read = ScriptReader.Read(script);
            Assert.True(read.IsGenuine, $"Model {run} was not recognised.");
            Assert.Equal(Describe(model), Describe(read.Model!));
            Assert.Equal(script, SieveGenerator.Generate(read.Model!).Content);
        }
    }

    [Fact]
    public void No_text_ever_leaves_its_string()
    {
        var models = new RandomModels(seed: 1229);
        for (var run = 0; run < RoundTrips / 2; run++)
        {
            var model = models.Next();
            var script = SieveGenerator.Generate(model);

            // The same model with harmless texts has the same structure, token by token.
            var tokens = SieveLexer.Read(script.Text());
            var harmless = SieveLexer.Read(SieveGenerator.Generate(Harmless(model)).Text());
            Assert.Equal(Structure(harmless), Structure(tokens));

            // And after the server has replaced the variables, every text is what the user typed.
            var variables = new Dictionary<string, string> { ["cl_d"] = "$" };
            var values = tokens.Where(token => token.Kind == 's').Select(token => SieveLexer.Expand(token.Value, variables)).ToHashSet();
            Assert.Subset(values, UserTexts(model).ToHashSet());
        }
    }

    [Theory]
    [InlineData("a\"; discard; #", "\"a\\\"; discard; #\"")]
    [InlineData("back\\", "\"back\\\\\"")]
    [InlineData("${cl_me_to}", "\"${cl_d}{cl_me_to}\"")]
    [InlineData("$${a} ${${b}}", "\"$${cl_d}{a} ${cl_d}{${cl_d}{b}}\"")]
    [InlineData("Größe 日本 😀", "\"Größe 日本 😀\"")]
    public void Strings_are_escaped(string text, string expected) => Assert.Equal(expected, new SieveCode().Quote(text));

    [Theory]
    [InlineData("one\ntwo", "text:\r\none\r\ntwo\r\n.\r\n")]
    [InlineData(".\n..\n.x", "text:\r\n..\r\n...\r\n..x\r\n.\r\n")]
    [InlineData("a\n${b}", "text:\r\na\r\n${cl_d}{b}\r\n.\r\n")]
    [InlineData("a \"quoted\" \\ line", "\"a \\\"quoted\\\" \\\\ line\"")]
    public void Long_texts_are_blocks_with_doubled_dots(string text, string expected) => Assert.Equal(expected, new SieveCode().Block(text));

    [Theory]
    [InlineData("line\r\nbreak")]
    [InlineData("nul\0")]
    [InlineData("bell\a")]
    [InlineData("lone surrogate high")]
    [InlineData("lone surrogate low")]
    [InlineData("separator \u2028")]
    [InlineData(null)]
    public void What_validation_should_have_refused_is_never_written(string? text)
    {
        // Attributes are stored as UTF-8 and cannot hold a lone surrogate.
        text = text?.Replace("high", "\ud83d", StringComparison.Ordinal).Replace("low", "\ude00", StringComparison.Ordinal);
        Assert.Throws<InvalidModelException>(() => new SieveCode().Quote(text));
        Assert.Throws<InvalidModelException>(() => SieveGenerator.Generate(
            Sample.Model(Sample.Rule("r", new SubjectCondition([text!]), new FlagAction()) with { Enabled = false })));
    }

    [Theory]
    [InlineData("a b@example.org")]
    [InlineData("a@EXAMPLE.org")]
    [InlineData("a${x}@example.org")]
    [InlineData("a@example.org\"; stop; \"")]
    [InlineData("jörg@example.org")]
    [InlineData("")]
    public void Addresses_have_to_be_in_their_normal_form(string address) =>
        Assert.Throws<InvalidModelException>(() => new SieveCode().Address(address));

    [Fact]
    public void Wildcards_in_an_own_address_are_taken_literally()
    {
        var model = Sample.Model(Sample.Rule("r", new RecipientIsMeCondition(RecipientScope.To), new FlagAction())) with
        {
            Own = new OwnAddresses(["50*off?@example.org"], ["second.example"], "+")
        };
        var code = SieveGenerator.Generate(model).Code();
        Assert.Contains("address :matches :all \"to\" [\"50\\\\*off\\\\?+*@example.org\"]", code, StringComparison.Ordinal);
        Assert.Contains("address :is :domain \"to\" [\"second.example\"]) { set \"cl_me_to\" \"1\"; }", code, StringComparison.Ordinal);
    }

    [GeneratedRegex("sha256:[0-9a-f]{64}")]
    private static partial Regex Digest();

    [Fact]
    public void A_formatted_reply_is_sent_as_text_and_as_html()
    {
        var reply = new AutomaticReply
        {
            Mode = AutomaticReplyMode.AlwaysEnabled,
            Subject = "Out of office",
            Text = "Away ${x}\n.\n-- \nGr\u00f6\u00dfe",
            Html = "<div><b>Away</b> ${x} &amp; \"q\"</div>\n.hidden {color:red}\n<div>Gr\u00f6\u00dfe " + new string('=', 60) + "</div>",
            ExternalText = "Outside",
            ExternalHtml = "<i>Outside</i>"
        };
        var script = SieveGenerator.Generate(WithReply(reply));
        var code = script.Code();
        Assert.Contains("# cowlook:script {\"v\":2}", script.Text(), StringComparison.Ordinal);
        Assert.Equal(2, Regex.Count(code, """
            vacation :days 7 :handle "cowlook-5x?"
                         :subject "Out of office"
                         :from "[^\r\n]+"
                         :addresses \[[^\]]+\]
                         :mime text:
            Content-Type: multipart/alternative; boundary="=_cowlook_[0-9a-f]{16}"

            """.ReplaceLineEndings("\r\n")));
        Assert.DoesNotContain("variables", script.Extensions);

        // Nothing of what somebody has written can end the text, begin a part or be taken for a variable.
        var entity = code[(code.IndexOf("text:\r\n", StringComparison.Ordinal) + 7)..code.IndexOf("\r\n.\r\n", StringComparison.Ordinal)];
        Assert.All(entity.Split("\r\n"), line => Assert.True(line.Length <= 78 && !line.StartsWith('.') && line.All(character => character is >= ' ' and <= '~'), line));
        Assert.DoesNotContain('$', entity);
        var boundary = Regex.Match(entity, "boundary=\"([^\"]+)\"").Groups[1].Value;
        var parts = entity.Split("--" + boundary);
        Assert.Equal((4, "--"), (parts.Length, parts[3]));
        Assert.Equal(reply.Text, Decode(parts[1], "plain"));
        Assert.Equal("<!DOCTYPE html>\n<html><head><meta http-equiv=\"Content-Type\" content=\"text/html; charset=utf-8\"></head><body>\n" + reply.Html + "\n</body></html>", Decode(parts[2], "html"));

        var read = ScriptReader.Read(script.Content);
        Assert.True(read.IsGenuine);
        Assert.Equal((reply.Html, reply.ExternalHtml), (read.Model!.Reply.Reply.Html, read.Model.Reply.Reply.ExternalHtml));

        static string Decode(string part, string type)
        {
            var header = $"\r\nContent-Type: text/{type}; charset=utf-8\r\nContent-Transfer-Encoding: quoted-printable\r\n\r\n";
            Assert.StartsWith(header, part, StringComparison.Ordinal);
            var content = part[header.Length..^2].Replace("=\r\n", "", StringComparison.Ordinal).Replace("\r\n", "\n", StringComparison.Ordinal);
            return System.Text.Encoding.UTF8.GetString(System.Text.Encoding.Latin1.GetBytes(
                Regex.Replace(content, "=([0-9A-F]{2})", match => ((char)Convert.ToByte(match.Groups[1].Value, 16)).ToString())));
        }
    }

    [Fact]
    public void Another_formatting_is_another_reply_and_html_needs_its_text()
    {
        var reply = new AutomaticReply { Mode = AutomaticReplyMode.AlwaysEnabled, Text = "Away" };
        var before = WithReply(reply);
        int Number(AutomaticReply next) => ScriptModels.Create(
            RuleSet.Empty, next, MailForwarding.Off, null, before, Sample.Context, new(2027, 1, 1, 0, 0, 0, TimeSpan.Zero)).Reply.Number;
        Assert.Equal(before.Reply.Number, Number(reply));
        Assert.NotEqual(before.Reply.Number, Number(reply with { Html = "<b>Away</b>" }));
        Assert.NotEqual(before.Reply.Number, Number(reply with { ExternalText = null, ExternalHtml = "<b>Away</b>" }));
        Assert.Throws<InvalidModelException>(() => SieveGenerator.Generate(WithReply(reply with { ExternalHtml = "<b>Away</b>" })));
    }

    private static ScriptModel WithReply(AutomaticReply reply) =>
        Sample.Model() with { Reply = new ScriptReply(reply, 5, new ReplySender("anna@example.org", "Anna Schmidt")) };

    // Records compare lists by reference, their JSON compares by content.
    private static string Describe(ScriptModel model) => System.Text.Json.JsonSerializer.Serialize(model);

    // Protecting a dollar sign needs an extension and a variable. That is the only difference a text may make.
    private static string Structure(List<SieveLexer.Token> tokens)
    {
        var code = string.Join(' ', tokens.Select(token => token.Kind == 's' ? "\"\"" : token.Value)).Replace("set \"\" \"\" ; ", "", StringComparison.Ordinal);
        return code.StartsWith("require ", StringComparison.Ordinal) ? code[(code.IndexOf(';', StringComparison.Ordinal) + 2)..] : code;
    }

    private static IEnumerable<string> UserTexts(ScriptModel model)
    {
        foreach (var rule in model.Rules.Where(rule => rule.Enabled))
        {
            foreach (var condition in rule.Conditions.Concat(rule.Exceptions))
            {
                foreach (var value in condition switch
                {
                    SubjectCondition c => c.Values,
                    SenderAddressCondition c => c.Values,
                    RecipientAddressCondition c => c.Values,
                    SubjectOrBodyCondition c => c.Values,
                    BodyCondition c => c.Values,
                    HeaderCondition c => [c.Name, .. c.Values],
                    _ => []
                })
                {
                    yield return value;
                }
            }

            foreach (var action in rule.Actions)
            {
                if (action is MoveToFolderAction or CopyToFolderAction)
                {
                    yield return (action as MoveToFolderAction)?.FolderPath ?? ((CopyToFolderAction)action).FolderPath!;
                }
            }
        }

        if (model.Reply.Reply.Mode != AutomaticReplyMode.Disabled)
        {
            if (model.Reply.Reply.Html is null)
            {
                yield return model.Reply.Reply.Text!;
            }

            if (model.Reply.Reply.Subject is { } subject)
            {
                yield return subject;
            }
        }
    }

    private static ScriptModel Harmless(ScriptModel model)
    {
        static IReadOnlyList<string> Clean(IReadOnlyList<string> values) => [.. values.Select(_ => "x")];
        static RuleCondition CleanCondition(RuleCondition condition) => condition switch
        {
            SubjectCondition c => new SubjectCondition(Clean(c.Values)),
            SenderAddressCondition c => new SenderAddressCondition(Clean(c.Values)),
            RecipientAddressCondition c => new RecipientAddressCondition(Clean(c.Values)),
            SubjectOrBodyCondition c => new SubjectOrBodyCondition(Clean(c.Values)),
            BodyCondition c => new BodyCondition(Clean(c.Values)),
            HeaderCondition c => new HeaderCondition("X", Clean(c.Values)),
            _ => condition
        };
        static RuleAction CleanAction(RuleAction action) => action switch
        {
            MoveToFolderAction a => a with { FolderPath = "x" },
            CopyToFolderAction a => a with { FolderPath = "x" },
            _ => action
        };
        return model with
        {
            Folders = new ScriptFolders("x", "x"),
            Previous = model.Previous is null ? null : model.Previous with { Name = "x" },
            Reply = model.Reply with
            {
                From = model.Reply.From with { Name = "x" },
                Reply = model.Reply.Reply with
                {
                    Text = "x",
                    ExternalText = model.Reply.Reply.ExternalText is null ? null : "x",
                    Html = model.Reply.Reply.Html is null ? null : "x",
                    ExternalHtml = model.Reply.Reply.ExternalHtml is null ? null : "x",
                    Subject = model.Reply.Reply.Subject is null ? null : "x"
                }
            },
            Rules =
            [
                .. model.Rules.Select(rule => rule with
                {
                    Name = "x",
                    Conditions = [.. rule.Conditions.Select(CleanCondition)],
                    Exceptions = [.. rule.Exceptions.Select(CleanCondition)],
                    Actions = [.. rule.Actions.Select(CleanAction)]
                })
            ]
        };
    }
}
