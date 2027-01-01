using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Cowlook.Core.Rules;

namespace Cowlook.Providers.Sieve.Script;

/// <summary>
/// Turns the model into cowlook's script. A pure function: the same model gives the same bytes, which is how the reader
/// recognises a script nobody else touched. The parts and their order are explained in architecture 08, 6.2.
/// </summary>
internal static class SieveGenerator
{
    /// <summary>Raise it with every change of what is generated, or untouched scripts look like changed ones.</summary>
    public const int Version = 2;

    /// <summary>What needs nothing newer is still written exactly as v0.0.3 did, number included. So no script of it looks like a changed one.</summary>
    private const int PlainVersion = 1;

    public const string BlockStart = "# cowlook:script ";

    /// <summary>Followed by the digest of all other lines, so that a change without effect on the code is noticed as well.</summary>
    public const string BlockEnd = "# cowlook:end ";

    public const string LinePrefix = "# cowlook:";

    private const string ToVariable = "cl_me_to";
    private const string CcVariable = "cl_me_cc";

    /// <exception cref="InvalidModelException">The model did not go through validation.</exception>
    public static GeneratedScript Generate(ScriptModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        CheckOwn(model.Own);
        var body = new SieveCode();
        var ruleParts = new List<ScriptPart>();
        WriteReply(body, model);
        WriteForwarding(body, model.Forwarding);
        WriteRules(body, model, ruleParts);
        WritePrevious(body, model.Previous);

        var head = new SieveCode();
        WriteGuard(head, model.Guard);
        WritePrelude(head, body, model.Own);

        var code = new SieveCode();
        code.Line("# Managed by cowlook. Changes made here by hand are reported to the user and not kept.");
        var extensions = SieveExtensions.All.Where(head.Extensions.Concat(body.Extensions).ToHashSet(StringComparer.Ordinal).Contains).ToArray();
        if (extensions.Length > 0)
        {
            code.Line($"require [{string.Join(", ", extensions.Select(name => $"\"{name}\""))}];");
        }

        code.Append(head);
        var block = new SieveCode();
        WriteBlock(block, model);
        var offset = block.LineCount + 1 + code.LineCount;
        code.Append(body);

        var utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
        var before = utf8.GetBytes(block.ToString());
        var after = utf8.GetBytes(code.ToString());
        return new GeneratedScript(
            [.. before, .. utf8.GetBytes(BlockEnd + ScriptReader.RevisionOf([.. before, .. after]) + "\r\n"), .. after],
            extensions,
            [.. ruleParts.Select(part => part with { FirstLine = part.FirstLine + offset, LastLine = part.LastLine + offset })]);
    }

    /// <summary>One line of JSON in printable ASCII, whatever the texts contain. So no text can end the comment it stands in.</summary>
    public static string ToJson<T>(T value, JsonTypeInfo<T> type)
    {
        var json = JsonSerializer.Serialize(value, type);
        if (json.AsSpan().IndexOfAnyExceptInRange(' ', '~') < 0)
        {
            return json;
        }

        var result = new StringBuilder(json.Length + 64);
        foreach (var character in json)
        {
            if (character is >= ' ' and <= '~')
            {
                result.Append(character);
            }
            else
            {
                result.Append(CultureInfo.InvariantCulture, $"\\u{(int)character:x4}");
            }
        }

        return result.ToString();
    }

    private static void WriteBlock(SieveCode code, ScriptModel model)
    {
        var json = ScriptJson.Context;
        code.Line(BlockStart + ToJson(new ScriptHeader(HasFormatting(model.Reply.Reply) ? Version : PlainVersion), json.ScriptHeader));
        if (model.Guard is not null)
        {
            code.Line(LinePrefix + "guard " + ToJson(model.Guard, json.SpamGuard));
        }

        code.Line(LinePrefix + "own " + ToJson(model.Own, json.OwnAddresses));
        code.Line(LinePrefix + "folders " + ToJson(model.Folders, json.ScriptFolders));
        code.Line(LinePrefix + "autoReply " + ToJson(model.Reply, json.ScriptReply));
        code.Line(LinePrefix + "forwarding " + ToJson(model.Forwarding, json.MailForwarding));
        foreach (var rule in model.Rules)
        {
            code.Line(LinePrefix + "rule " + ToJson(rule, json.MailRule));
        }

        if (model.Previous is not null)
        {
            code.Line(LinePrefix + "previous " + ToJson(model.Previous, json.ScriptPrevious));
        }
    }

    private static bool HasFormatting(AutomaticReply reply) => reply.Html is not null || reply.ExternalHtml is not null;

    private static void WriteGuard(SieveCode code, SpamGuard? guard)
    {
        if (guard is null)
        {
            return;
        }

        // "stop" keeps the message, so the scripts of the mail server that follow still run and file it into Junk.
        code.Line();
        code.Line($"if header :contains {HeaderName(code, guard.Header)} {code.Quote(guard.Value)} {{ stop; }}");
    }

    private static void WritePrelude(SieveCode code, SieveCode body, OwnAddresses own)
    {
        if (!body.UsesDollar && !body.UsesRecipient)
        {
            return;
        }

        code.Require(SieveExtensions.Variables);
        code.Line();
        if (body.UsesDollar)
        {
            code.Line($"set \"{SieveCode.DollarVariable}\" \"$\";");
        }

        // Without any address the variables stay empty, which means "not addressed".
        if (body.UsesRecipient && own.Addresses.Count + own.Domains.Count > 0)
        {
            code.Line($"if {OwnTest(code, own, "to").Render(3)} {{ set \"{ToVariable}\" \"1\"; }}");
            code.Line($"if {OwnTest(code, own, "cc").Render(3)} {{ set \"{CcVariable}\" \"1\"; }}");
        }
    }

    private static void CheckOwn(OwnAddresses own)
    {
        if (!own.Addresses.All(MailAddressSyntax.IsNormalized)
            || !own.Domains.All(domain => MailAddressSyntax.TryNormalizeDomain(domain, out var normalized) && normalized == domain)
            || (own.Delimiter is not null && !FilterText.IsSingleLine(own.Delimiter)))
        {
            throw new InvalidModelException("An own address is not in its normal form.");
        }
    }

    private static SieveTest OwnTest(SieveCode code, OwnAddresses own, string header)
    {
        var tests = new List<SieveTest>();
        if (own.Addresses.Count > 0)
        {
            tests.Add(new($"address :is :all \"{header}\" {code.AddressList(own.Addresses)}"));
            if (!string.IsNullOrEmpty(own.Delimiter))
            {
                var patterns = own.Addresses.Select(address => TagPattern(address, own.Delimiter)).ToArray();
                tests.Add(new($"address :matches :all \"{header}\" {code.QuoteList(patterns)}"));
            }
        }

        if (own.Domains.Count > 0)
        {
            tests.Add(new($"address :is :domain \"{header}\" {code.QuoteList(own.Domains)}"));
        }

        return SieveTest.AnyOf(tests);
    }

    // user@example.org with any tag: user+*@example.org. Local parts may contain the wildcards themselves.
    private static string TagPattern(string address, string delimiter)
    {
        var at = address.LastIndexOf('@');
        return EscapePattern(address[..at] + delimiter) + "*" + EscapePattern(address[at..]);
    }

    private static string EscapePattern(string text) => text
        .Replace("\\", "\\\\", StringComparison.Ordinal)
        .Replace("*", "\\*", StringComparison.Ordinal)
        .Replace("?", "\\?", StringComparison.Ordinal);

    private static void WriteReply(SieveCode code, ScriptModel model)
    {
        var (reply, number, from) = model.Reply;
        if (reply.Mode == AutomaticReplyMode.Disabled)
        {
            CheckReply(new SieveCode(), reply, from);
            return;
        }

        CheckReply(code, reply, from);
        code.Require(SieveExtensions.Vacation);
        var tests = new List<SieveTest>();
        if (reply.Mode == AutomaticReplyMode.Scheduled)
        {
            AddPeriod(code, tests, "ge", reply.Start);
            AddPeriod(code, tests, "lt", reply.End);
        }

        // Neither mailing lists nor other machines get an answer.
        tests.Add(new("not exists [\"list-id\", \"list-unsubscribe\", \"list-post\"]"));
        tests.Add(new("not header :contains \"auto-submitted\" [\"auto-replied\", \"auto-generated\", \"auto-notified\"]"));
        tests.Add(new("not header :is \"precedence\" [\"bulk\", \"list\", \"junk\"]"));

        var isSplit = reply.ExternalAudience == ReplyAudience.None || reply.ExternalText is not null;
        var isInternal = isSplit ? InternalTest(code, model.Own) : null;
        if (reply.ExternalAudience == ReplyAudience.None)
        {
            tests.Add(isInternal!);
        }

        code.Line();
        code.Line($"if {SieveTest.AllOf(tests).Render(3)} {{");
        if (reply.ExternalAudience == ReplyAudience.None || isInternal is null)
        {
            WriteVacation(code, "  ", model, $"cowlook-{Number(number)}", reply.Text, reply.Html);
        }
        else
        {
            code.Line($"  if {isInternal.Render(5)} {{");
            WriteVacation(code, "    ", model, $"cowlook-{Number(number)}", reply.Text, reply.Html);
            code.Line("  } else {");
            WriteVacation(code, "    ", model, $"cowlook-{Number(number)}x", reply.ExternalText, reply.ExternalHtml);
            code.Line("  }");
        }

        code.Line("}");
    }

    private static void CheckReply(SieveCode code, AutomaticReply reply, ReplySender from)
    {
        if (!Enum.IsDefined(reply.Mode) || !Enum.IsDefined(reply.ExternalAudience)
            || reply.ReplyIntervalDays is < 1 or > FilterLimits.MaxReplyIntervalDays)
        {
            throw new InvalidModelException("The automatic reply contains an unknown value.");
        }

        code.Address(from.Address);
        foreach (var line in new[] { from.Name, reply.Subject })
        {
            if (line is not null)
            {
                new SieveCode().Quote(line);
            }
        }

        foreach (var (text, html) in new[] { (reply.Text, reply.Html), (reply.ExternalText, reply.ExternalHtml) })
        {
            if (text is not null)
            {
                new SieveCode().Block(text);
            }

            if (html is not null)
            {
                new SieveCode().Block(html);
                if (text is null)
                {
                    throw new InvalidModelException("A formatted reply has no plain text.");
                }
            }
        }
    }

    // The sender of the envelope is tested as well, because that is where the reply goes. A forged From line alone must not
    // obtain the internal text.
    private static SieveTest InternalTest(SieveCode code, OwnAddresses own)
    {
        code.Require(SieveExtensions.Envelope);
        var domains = code.QuoteList(own.InternalDomains());
        return SieveTest.AllOf(new SieveTest($"address :is :domain \"from\" {domains}"), new SieveTest($"envelope :is :domain \"from\" {domains}"));
    }

    private static void AddPeriod(SieveCode code, List<SieveTest> tests, string relation, DateTimeOffset? time)
    {
        if (time is { } instant)
        {
            // Both sides have the same fixed form in UTC, so comparing the texts compares the times.
            var text = instant.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'+00:00'", CultureInfo.InvariantCulture);
            code.Require(SieveExtensions.Date, SieveExtensions.Relational);
            tests.Add(new($"currentdate :zone \"+0000\" :value \"{relation}\" \"iso8601\" \"{text}\""));
        }
    }

    private static void WriteVacation(SieveCode code, string indent, ScriptModel model, string handle, string? text, string? html)
    {
        var next = indent + "         ";
        var reply = model.Reply.Reply;
        code.Line($"{indent}vacation :days {Number(reply.ReplyIntervalDays)} :handle \"{handle}\"");
        if (reply.Subject is not null)
        {
            code.Line($"{next}:subject {code.Quote(reply.Subject)}");
        }

        code.Line($"{next}:from {code.Quote(MailboxHeader.Format(model.Reply.From))}");
        if (model.Own.Addresses.Count > 0)
        {
            code.Line($"{next}:addresses {code.AddressList(model.Own.Addresses)}");
        }

        code.Line($"{next}{(html is null ? code.Block(text) : $":mime {code.Block(ReplyEntity.Format(text!, html))}")};");
    }

    private static void WriteForwarding(SieveCode code, MailForwarding forwarding)
    {
        var target = forwarding.Enabled ? code : new SieveCode();
        if (forwarding.Addresses.Count == 0)
        {
            if (forwarding.Enabled)
            {
                throw new InvalidModelException("Forwarding has no address.");
            }

            return;
        }

        target.Line();
        foreach (var address in forwarding.Addresses)
        {
            WriteRedirect(target, "", address, forwarding.KeepCopy);
        }

        if (!forwarding.KeepCopy)
        {
            // Without ":copy" the message leaves the mailbox, unless the server finds a loop and keeps it.
            target.Line("stop;");
        }
    }

    private static void WriteRedirect(SieveCode code, string indent, string address, bool keepCopy)
    {
        if (keepCopy)
        {
            code.Require(SieveExtensions.Copy);
        }

        code.Line($"{indent}redirect {(keepCopy ? ":copy " : "")}{code.Address(address)};");
    }

    private static void WriteRules(SieveCode code, ScriptModel model, List<ScriptPart> parts)
    {
        if (model.Rules.Count > FilterLimits.MaxRules || model.Rules.DistinctBy(rule => rule?.Id).Count() != model.Rules.Count)
        {
            throw new InvalidModelException("There are too many rules, or two have the same id.");
        }

        foreach (var rule in model.Rules)
        {
            // A rule that is switched off produces no code, but it is checked like the others.
            var target = rule.Enabled ? code : new SieveCode();
            target.Line();
            var first = target.LineCount + 1;
            WriteRule(target, model, rule);
            if (rule.Enabled)
            {
                parts.Add(new ScriptPart(first, target.LineCount, rule.Id));
            }
        }
    }

    private static void WriteRule(SieveCode code, ScriptModel model, MailRule rule)
    {
        if (!FilterText.IsSingleLine(rule.Name) || !Enum.IsDefined(rule.Match) || rule.Conditions.Count == 0 || rule.Actions.Count == 0)
        {
            throw new InvalidModelException("A rule is incomplete.");
        }

        // The comment is for people. Roundcube names its rules the same way.
        code.Line($"# rule:[{rule.Name}]");
        var conditions = rule.Conditions.Select(condition => ConditionTest(code, condition)).ToArray();
        var exceptions = rule.Exceptions.Select(condition => SieveTest.Not(ConditionTest(code, condition))).ToArray();
        var test = rule.Match == RuleMatch.Any
            ? SieveTest.AllOf([SieveTest.AnyOf(conditions), .. exceptions])
            : SieveTest.AllOf([.. conditions, .. exceptions]);
        code.Line($"if {test.Render(3)} {{");
        foreach (var action in rule.Actions)
        {
            WriteAction(code, model.Folders, action);
        }

        if (rule.StopProcessing)
        {
            code.Line("  stop;");
        }

        code.Line("}");
    }

    private static SieveTest ConditionTest(SieveCode code, RuleCondition condition)
    {
        switch (condition)
        {
            case FromCondition from:
                return new($"address :is :all \"from\" {code.AddressList(from.Addresses)}");
            case ToCondition to:
                return new($"address :is :all [\"to\", \"cc\"] {code.AddressList(to.Addresses)}");
            case SubjectCondition subject:
                return new($"header :contains \"subject\" {code.QuoteList(subject.Values)}");
            case SenderAddressCondition sender:
                return new($"address :contains :all \"from\" {code.QuoteList(sender.Values)}");
            case RecipientAddressCondition recipient:
                return new($"address :contains :all [\"to\", \"cc\"] {code.QuoteList(recipient.Values)}");
            case HeaderCondition header:
                return new($"header :contains {HeaderName(code, header.Name)} {code.QuoteList(header.Values)}");
            case BodyCondition body:
                return BodyTest(code, body.Values);
            case SubjectOrBodyCondition either:
                return SieveTest.AnyOf(new SieveTest($"header :contains \"subject\" {code.QuoteList(either.Values)}"), BodyTest(code, either.Values));
            case HasAttachmentCondition:
                code.Require(SieveExtensions.Mime);
                return new("header :mime :anychild :contains \"Content-Disposition\" \"attachment\"");
            case SizeCondition size:
                return SizeTest(size);
            case AllMessagesCondition:
                return new("true");
            case RecipientIsMeCondition me:
                return RecipientTest(code, me.Scope);
            default:
                throw new InvalidModelException("A condition is missing or unknown.");
        }
    }

    private static SieveTest BodyTest(SieveCode code, IReadOnlyList<string> values)
    {
        code.Require(SieveExtensions.Body);
        return new($"body :text :contains {code.QuoteList(values)}");
    }

    // Sieve's bounds are exclusive and cowlook's are not.
    private static SieveTest SizeTest(SizeCondition size)
    {
        var tests = new List<SieveTest>();
        if (size.MinBytes is { } minimum)
        {
            tests.Add(new($"size :over {Size(minimum, -1)}"));
        }

        if (size.MaxBytes is { } maximum)
        {
            tests.Add(new($"size :under {Size(maximum, 1)}"));
        }

        return tests.Count > 0 ? SieveTest.AllOf(tests) : throw new InvalidModelException("A size has no bound.");
    }

    private static string Size(long bytes, int offset) => bytes is >= 1 and <= FilterLimits.MaxSizeBytes
        ? Number(bytes + offset)
        : throw new InvalidModelException("A size is out of range.");

    private static SieveTest RecipientTest(SieveCode code, RecipientScope scope)
    {
        SieveTest Is(string variable, string value) => new($"string :is {code.RecipientFlag(variable)} \"{value}\"");
        switch (scope)
        {
            case RecipientScope.To:
                return Is(ToVariable, "1");
            case RecipientScope.Cc:
                return Is(CcVariable, "1");
            case RecipientScope.ToOrCc:
                return SieveTest.AnyOf(Is(ToVariable, "1"), Is(CcVariable, "1"));
            case RecipientScope.NotTo:
                return Is(ToVariable, "");
            case RecipientScope.Only:
                code.Require(SieveExtensions.Relational, SieveExtensions.Numeric);
                return SieveTest.AllOf(
                    Is(ToVariable, "1"),
                    new SieveTest("address :count \"eq\" :comparator \"i;ascii-numeric\" [\"to\", \"cc\"] \"1\""));
            default:
                throw new InvalidModelException("A condition contains an unknown value.");
        }
    }

    private static void WriteAction(SieveCode code, ScriptFolders folders, RuleAction action)
    {
        switch (action)
        {
            case MarkAsReadAction:
                code.Require(SieveExtensions.Flags);
                code.Line("  addflag \"\\\\Seen\";");
                break;
            case FlagAction:
                code.Require(SieveExtensions.Flags);
                code.Line("  addflag \"\\\\Flagged\";");
                break;
            case CategorizeAction categorize:
                code.Require(SieveExtensions.Flags);
                code.Line($"  addflag {Category(code, categorize.Category)};");
                break;
            case CopyToFolderAction copy:
                code.Require(SieveExtensions.FileInto, SieveExtensions.Copy);
                code.Line($"  fileinto :copy {Folder(code, copy.FolderPath)};");
                break;
            case RedirectToAction redirect when redirect.Recipients.Count > 0:
                foreach (var recipient in redirect.Recipients)
                {
                    WriteRedirect(code, "  ", recipient, keepCopy: true);
                }

                break;
            case MoveToFolderAction move:
                WriteFileInto(code, move.FolderPath);
                break;
            case DeleteAction:
                WriteFileInto(code, folders.Trash);
                break;
            case MarkAsJunkAction:
                WriteFileInto(code, folders.Junk);
                break;
            default:
                throw new InvalidModelException("An action is missing or unknown.");
        }
    }

    private static void WriteFileInto(SieveCode code, string? folder)
    {
        code.Require(SieveExtensions.FileInto);
        code.Line($"  fileinto {Folder(code, folder)};");
    }

    private static string Folder(SieveCode code, string? path) =>
        string.IsNullOrEmpty(path) ? throw new InvalidModelException("A folder has no path.") : code.Quote(path);

    private static string Category(SieveCode code, string keyword) =>
        FilterText.IsCategory(keyword) ? code.Quote(keyword) : throw new InvalidModelException("The keyword of a category is not usable.");

    private static string HeaderName(SieveCode code, string name) =>
        FilterText.IsHeaderName(name) ? code.Quote(name) : throw new InvalidModelException("The name of a header is not usable.");

    private static void WritePrevious(SieveCode code, ScriptPrevious? previous)
    {
        if (previous is null)
        {
            return;
        }

        if (previous.Name.Length == 0 || !FilterText.IsSingleLine(previous.Name))
        {
            throw new InvalidModelException("The previous script has no usable name.");
        }

        if (previous.Enabled)
        {
            // Last, because a "stop" in it also ends this script. Optional, because SOGo deletes its script before writing it.
            code.Require(SieveExtensions.Include);
            code.Line();
            code.Line($"include :personal :optional {code.QuoteConstant(previous.Name)};");
        }
    }

    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);
}
