using System.Buffers;
using System.Collections.Frozen;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Mail;
using Cowlook.Core.Rules;
using NodaTime;

namespace Cowlook.Core.Sogo;

/// <summary>
/// Makes rules of SOGo's filters. Where cowlook has nothing that does the same, it says so and makes nothing: a rule that catches other mail
/// than before would be worse than none. Small differences are named.
/// </summary>
public sealed class SogoConverter(FilterContext context, RuleCapabilities capabilities)
{
    private const string Inbox = "INBOX";
    private static readonly SearchValues<char> PatternSigns = SearchValues.Create(@"\^$.|?*+()[]{}");

    /// <summary>What programs note at a message by themselves. In SOGo's settings the first ones stand for flags of the mail server.</summary>
    private static readonly FrozenSet<string> Marks = FrozenSet.Create(StringComparer.Ordinal, "answered", "deleted", "draft", "junk", "not_junk", "notjunk", "nonjunk",
        "$junk", "$notjunk", "$nonjunk", "$forwarded", "$mdnsent", "$submitted", "$submitpending", MessageMarks.PinKeyword);

    private readonly FolderId? _inbox = context.Folders.Where(folder => folder.Value.Equals(Inbox, StringComparison.OrdinalIgnoreCase)).Select(folder => (FolderId?)folder.Key).FirstOrDefault();

    /// <param name="number">Its place, for a filter that has neither a name nor a text to make one of.</param>
    /// <param name="isMoved">Whether an earlier filter can have taken the message out of the inbox, as <see cref="Moves"/> says. Then "keep" puts it back.</param>
    public SogoRule Convert(SogoFilter filter, int number, bool isMoved = false)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var notes = new SortedSet<string>(StringComparer.Ordinal);
        try
        {
            if (filter.Text is { } text)
            {
                throw new ObstacleException(SogoObstacles.Unknown, text);
            }

            var (conditions, exceptions) = ReadTests(filter, notes);
            var (actions, stops) = ReadActions(filter.Actions, isMoved, notes);
            CheckSupport(conditions, exceptions, actions);
            var name = NameOf(filter, number);
            return new(name, filter.IsActive, new()
            {
                Id = default, Name = name, Enabled = filter.IsActive, Match = filter.IsAny ? RuleMatch.Any : RuleMatch.All, Conditions = conditions, Exceptions = exceptions, Actions = actions, StopProcessing = stops
            }, [.. notes]);
        }
        catch (ObstacleException obstacle)
        {
            return new(NameOf(filter, number), filter.IsActive, Rule: null, [], obstacle.Code, obstacle.Detail);
        }
    }

    /// <summary>Whether a message can leave the inbox by a filter and still come to the next one.</summary>
    public static bool Moves(SogoFilter filter)
    {
        ArgumentNullException.ThrowIfNull(filter);
        return filter.IsActive && filter.Actions.Any(action => action.Method is "fileinto" or "discard" or "redirect") && filter.Actions.All(action => action.Method is not ("keep" or "stop"));
    }

    /// <param name="zone">In which a day of the person begins and ends.</param>
    public static (AutomaticReply Reply, IReadOnlyList<string> Notes) Convert(SogoReply reply, DateTimeZone zone, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(reply);
        var notes = new List<string>();
        var start = reply.Start is { } first ? LocalDate.FromDateOnly(first).AtStartOfDayInZone(zone).ToDateTimeOffset().ToUniversalTime() : (DateTimeOffset?)null;
        var end = reply.End is { } last ? LocalDate.FromDateOnly(last).PlusDays(1).AtStartOfDayInZone(zone).ToDateTimeOffset().ToUniversalTime() : (DateTimeOffset?)null;
        var mode = start is null && end is null ? AutomaticReplyMode.AlwaysEnabled : AutomaticReplyMode.Scheduled;
        if (reply.HasHours)
        {
            notes.Add(SogoNotes.Hours);
            mode = AutomaticReplyMode.Disabled;
        }
        else if (!reply.IsOn || end <= now || end <= start)
        {
            notes.Add(SogoNotes.Off);
            mode = AutomaticReplyMode.Disabled;
        }

        // SOGo puts the subject of the message in place of this. The mail server does so by itself, if nobody names another one.
        var namesSubject = reply.Subject?.Contains("${", StringComparison.Ordinal) == true;
        if (namesSubject)
        {
            notes.Add(SogoNotes.Subject);
        }

        if (reply.DiscardsMail)
        {
            notes.Add(SogoNotes.KeepsMail);
        }

        var subject = namesSubject || string.IsNullOrWhiteSpace(reply.Subject) ? null : Clean(reply.Subject);
        return (new()
        {
            Mode = mode, Start = start, End = end, Subject = subject is { Length: > FilterLimits.MaxSubjectLength } ? subject[..FilterLimits.MaxSubjectLength] : subject,
            Text = new([.. FilterText.NormalizeLineBreaks(reply.Text).Where(character => character is '\n' or '\t' || !char.IsControl(character))]),
            ReplyIntervalDays = Math.Clamp(reply.Days, 1, FilterLimits.MaxReplyIntervalDays)
        }, notes);
    }

    /// <summary>The forwarding of cowlook comes before all rules. Where that would send on more than SOGo did, it becomes the last rule.</summary>
    /// <returns>The forwarding or the rule, and never both.</returns>
    public (MailForwarding? Forwarding, SogoRule? Rule, string? Obstacle, string? Detail) Convert(SogoForwarding forwarding, IReadOnlyList<SogoFilter> filters, string ruleName)
    {
        ArgumentNullException.ThrowIfNull(forwarding);
        ArgumentNullException.ThrowIfNull(filters);
        var active = filters.Where(filter => filter.IsActive).ToArray();
        try
        {
            var targets = forwarding.Addresses.Select(ReadTarget).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            var isSame = active.Length == 0 || (forwarding.KeepsCopy && (forwarding.IsFirst || active.All(filter => filter.Actions.All(action => action.Method != "stop"))));
            if (isSame)
            {
                return targets.Length <= FilterLimits.MaxForwardingAddresses ? (new(Enabled: true, targets, forwarding.KeepsCopy), null, null, null) : throw new ObstacleException(SogoObstacles.Unsupported);
            }

            var rule = Convert(new SogoFilter(ruleName, IsActive: true, IsAny: false, [],
                [.. targets.Select(target => new SogoFilterAction("redirect", target)), .. forwarding.KeepsCopy ? [new SogoFilterAction("keep")] : Array.Empty<SogoFilterAction>()]), number: 0);
            return rule.Rule is null ? throw new ObstacleException(rule.Obstacle!, rule.Detail) : (null, rule with { Notes = [SogoNotes.AsRule, .. rule.Notes] }, null, null);
        }
        catch (ObstacleException obstacle)
        {
            return (null, null, obstacle.Code, obstacle.Detail);
        }
    }

    /// <summary>Whether two rules do the same, whatever they are called. So nobody gets one twice.</summary>
    public static bool AreSame(MailRule left, MailRule right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        return left.Match == right.Match && left.StopProcessing == right.StopProcessing && Describe(left) == Describe(right);

        static string Describe(MailRule rule) => string.Join('\n', [.. rule.Conditions.Select(Write), "-", .. rule.Exceptions.Select(Write), "-", .. rule.Actions.Select(WriteAction)]);

        static string Write(RuleCondition condition) => condition switch
        {
            FromCondition from => $"from {string.Join('\t', from.Addresses)}", ToCondition to => $"to {string.Join('\t', to.Addresses)}",
            SubjectCondition subject => $"subject {string.Join('\t', subject.Values)}", SenderAddressCondition sender => $"sender {string.Join('\t', sender.Values)}",
            RecipientAddressCondition recipient => $"recipient {string.Join('\t', recipient.Values)}", BodyCondition body => $"body {string.Join('\t', body.Values)}",
            SubjectOrBodyCondition either => $"either {string.Join('\t', either.Values)}", HeaderCondition header => $"header {header.Name} {string.Join('\t', header.Values)}",
            _ => $"{condition}"
        };

        static string WriteAction(RuleAction action) => action switch
        {
            MoveToFolderAction move => $"move {move.FolderId.Value}", CopyToFolderAction copy => $"copy {copy.FolderId.Value}", RedirectToAction redirect => $"redirect {string.Join('\t', redirect.Recipients)}",
            CategorizeAction categorize => $"categorize {categorize.Category}", _ => action.Kind
        };
    }

    private static string Clean(string text) => new([.. text.Where(character => !char.IsControl(character) && character is not ('\u2028' or '\u2029'))]);

    private static string NameOf(SogoFilter filter, int number)
    {
        var name = Clean(filter.Name ?? "").Trim();
        if (name.Length == 0)
        {
            // A script has no names. What it looks for and where it puts it says the most.
            var folder = filter.Actions.FirstOrDefault(action => action.Method == "fileinto")?.Argument?.Split('/')[^1];
            name = Clean(string.Join(" → ", new[] { filter.Tests.FirstOrDefault(test => test.Field != "size")?.Value.Trim('*'), folder }.Where(part => !string.IsNullOrWhiteSpace(part)))).Trim();
            name = name.Length == 0 ? $"SOGo {number.ToString(CultureInfo.InvariantCulture)}" : name;
        }

        return name.Length <= FilterLimits.MaxNameLength ? name : name[..FilterLimits.MaxNameLength];
    }

    private static (IReadOnlyList<RuleCondition> Conditions, IReadOnlyList<RuleCondition> Exceptions) ReadTests(SogoFilter filter, SortedSet<string> notes)
    {
        var (conditions, exceptions) = (new List<RuleCondition>(), new List<RuleCondition>());
        foreach (var test in filter.Tests)
        {
            var isNegated = test.Operator.EndsWith("_not", StringComparison.Ordinal);
            var operation = isNegated ? test.Operator[..^4] : test.Operator;
            if (test.Field == "size")
            {
                conditions.Add(ReadSize(test, operation, isNegated));
                continue;
            }

            (isNegated ? exceptions : conditions).Add(ReadText(test, operation, notes));
        }

        if (filter.IsAny && filter.Tests.Count > 1 && exceptions.Count != 0)
        {
            // An exception of cowlook counts against all conditions together.
            throw new ObstacleException(SogoObstacles.AnyNot);
        }

        if (conditions.Count == 0)
        {
            conditions.Add(new AllMessagesCondition());
        }

        return (conditions, exceptions);
    }

    /// <summary>SOGo counts in KiB and leaves out the bound itself, and cowlook counts in bytes with it. So a "not" is the other bound.</summary>
    private static SizeCondition ReadSize(SogoFilterTest test, string operation, bool isNegated)
    {
        if (!long.TryParse(test.Value, NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite, CultureInfo.InvariantCulture, out var size) || size is < 0 or > FilterLimits.MaxSizeBytes / 1024)
        {
            throw new ObstacleException(SogoObstacles.Unknown, test.Value);
        }

        var bytes = size * 1024;
        var condition = (operation, isNegated) switch
        {
            ("over", false) => new SizeCondition(MinBytes: bytes + 1), ("over", true) => new SizeCondition(MaxBytes: bytes),
            ("under", false) => new SizeCondition(MaxBytes: bytes - 1), ("under", true) => new SizeCondition(MinBytes: bytes),
            _ => throw new ObstacleException(SogoObstacles.Unknown, operation)
        };
        return condition is { MinBytes: < 1 } or { MaxBytes: < 1 } ? throw new ObstacleException(SogoObstacles.Unknown, test.Value) : condition;
    }

    private static RuleCondition ReadText(SogoFilterTest test, string operation, SortedSet<string> notes)
    {
        if (operation == "is" && test.Field is "from" or "to_or_cc" && MailAddressSyntax.TryNormalize(test.Value, out var address))
        {
            return test.Field == "from" ? new FromCondition([address]) : new ToCondition([address]);
        }

        var (text, isPart) = operation switch
        {
            "contains" => (test.Value, true),
            "is" => (test.Value, false),
            "matches" => ReadPattern(test.Value),
            "regex" when !test.Value.AsSpan().ContainsAny(PatternSigns) => (test.Value, true),
            "matches" or "regex" => throw new ObstacleException(SogoObstacles.Pattern, test.Value),
            _ => throw new ObstacleException(SogoObstacles.Unknown, operation)
        };
        if (!isPart)
        {
            notes.Add(SogoNotes.Contains);
        }

        if (string.IsNullOrWhiteSpace(text) || text.Length > FilterLimits.MaxValueLength || !FilterText.IsSingleLine(text))
        {
            throw new ObstacleException(SogoObstacles.Unknown, test.Value);
        }

        return test.Field switch
        {
            "from" => new SenderAddressCondition([text]),
            "to_or_cc" => new RecipientAddressCondition([text]),
            "to" => new HeaderCondition("To", [text]),
            "cc" => new HeaderCondition("Cc", [text]),
            "subject" => new SubjectCondition([text]),
            "body" => new BodyCondition([text]),
            "header" when test.Header is { } header && FilterText.IsHeaderName(header) => new HeaderCondition(header, [text]),
            _ => throw new ObstacleException(SogoObstacles.Unknown, test.Header ?? test.Field)
        };
    }

    /// <summary>Of <c>*text*</c> the text. A star or a question mark inside of it has no counterpart.</summary>
    /// <returns>The text, and whether the pattern was open at both ends.</returns>
    private static (string Text, bool IsPart) ReadPattern(string pattern)
    {
        var (text, stars) = (new StringBuilder(), new List<int>());
        for (var index = 0; index < pattern.Length; index++)
        {
            switch (pattern[index])
            {
                case '\\' when index + 1 < pattern.Length:
                    text.Append(pattern[++index]);
                    break;
                case '*':
                    stars.Add(text.Length);
                    break;
                case '?':
                    throw new ObstacleException(SogoObstacles.Pattern, pattern);
                default:
                    text.Append(pattern[index]);
                    break;
            }
        }

        return stars.Exists(star => star != 0 && star != text.Length) || text.Length == 0 ? throw new ObstacleException(SogoObstacles.Pattern, pattern)
            : ($"{text}", stars.Contains(0) && stars.Contains(text.Length));
    }

    private (IReadOnlyList<RuleAction> Actions, bool Stops) ReadActions(IReadOnlyList<SogoFilterAction> actions, bool isMoved, SortedSet<string> notes)
    {
        bool stops = false, keeps = false, discards = false, isRead = false, isFlagged = false;
        var (folders, targets, labels) = (new List<FolderId>(), new List<string>(), new List<string>());
        foreach (var action in actions)
        {
            switch (action.Method)
            {
                case "stop":
                    stops = true;
                    break;
                case "keep":
                    keeps = true;
                    break;
                case "discard":
                    discards = true;
                    break;
                case "addflag" when action.Argument == "seen":
                    isRead = true;
                    break;
                case "addflag" when action.Argument == "flagged":
                    isFlagged = true;
                    break;
                case "addflag" when ReadLabel(action.Argument) is { } label:
                    labels.Add(label);
                    break;
                case "addflag":
                    throw new ObstacleException(SogoObstacles.Label, action.Argument);
                case "fileinto":
                    var folder = FindFolder(action.Argument ?? "");
                    keeps |= folder == _inbox;
                    if (folder != _inbox && !folders.Contains(folder))
                    {
                        folders.Add(folder);
                    }

                    break;
                case "redirect":
                    targets.Add(ReadTarget(action.Argument ?? ""));
                    break;
                case "reject":
                    throw new ObstacleException(SogoObstacles.Reject, action.Argument);
                case "notify":
                    throw new ObstacleException(SogoObstacles.Notify, action.Argument);
                default:
                    throw new ObstacleException(SogoObstacles.Unknown, action.Method);
            }

            if (stops)
            {
                // What stands behind it never ran.
                break;
            }
        }

        var result = new List<RuleAction>();
        result.AddRange(isRead ? [new MarkAsReadAction()] : []);
        result.AddRange(isFlagged ? [new FlagAction()] : []);
        result.AddRange(labels.Distinct().Select(label => new CategorizeAction(label)));
        if (targets.Count != 0)
        {
            result.Add(new RedirectToAction([.. targets.Distinct(StringComparer.OrdinalIgnoreCase)]));
        }

        // The last folder takes the message itself, unless it stays in the inbox as well.
        result.AddRange(folders.SkipLast(keeps ? 0 : 1).Select(folder => new CopyToFolderAction(folder, context.PathOf(folder))));
        if (folders.Count != 0 && !keeps)
        {
            result.Add(new MoveToFolderAction(folders[^1], context.PathOf(folders[^1])));
        }
        else if (discards && !keeps && folders.Count == 0)
        {
            result.Add(new DeleteAction());
            notes.Add(SogoNotes.ToTrash);
        }
        else if (targets.Count != 0 && !keeps && folders.Count == 0)
        {
            notes.Add(SogoNotes.KeepsCopy);
        }

        if (keeps && isMoved && _inbox is { } back && result.Count != 0)
        {
            result.Add(new CopyToFolderAction(back, context.PathOf(back)));
        }

        if (result.Count == 0)
        {
            // "Leave it in the inbox", mostly so that no later filter gets it.
            var inbox = keeps || stops ? _inbox ?? throw new ObstacleException(SogoObstacles.Folder, Inbox) : throw new ObstacleException(SogoObstacles.Unknown);
            result.Add(stops ? new MoveToFolderAction(inbox, context.PathOf(inbox)) : new CopyToFolderAction(inbox, context.PathOf(inbox)));
        }

        return (result, stops);
    }

    /// <summary>A label of SOGo is a keyword at the mail server, and a category is one too. So the rule sets the same one, whatever it is called here.</summary>
    /// <returns>Null for what cannot be a category.</returns>
    private static string? ReadLabel(string? flag) => flag?.ToLowerInvariant() is { } keyword && FilterText.IsCategory(keyword) && !Marks.Contains(keyword) ? keyword : null;

    private FolderId FindFolder(string path)
    {
        // Folders from the time before UTF-8 are still in the encoding of IMAP, and the settings separate with a slash whatever the server does.
        var isForeign = context.ForeignRoots.Any(root => path.StartsWith(root, StringComparison.Ordinal));
        List<string> spellings = [path, DecodeFolder(path), path.Replace('/', '.'), DecodeFolder(path).Replace('/', '.')];
        if (isForeign && path.EndsWith($"/{Inbox}", StringComparison.OrdinalIgnoreCase))
        {
            // Some servers list the inbox of somebody else under the name of its owner, and take both.
            spellings.Add(DecodeFolder(path[..^(Inbox.Length + 1)]));
        }

        foreach (var spelling in spellings)
        {
            if (context.Folders.Where(folder => folder.Value == spelling || (spelling.Equals(Inbox, StringComparison.OrdinalIgnoreCase) && folder.Key == _inbox)).Select(folder => (FolderId?)folder.Key).FirstOrDefault() is { } found)
            {
                return found;
            }
        }

        throw new ObstacleException(isForeign ? SogoObstacles.ForeignFolder : SogoObstacles.Folder, DecodeFolder(path));
    }

    /// <summary>The modified UTF-7 of RFC 3501, 5.1.3. What is not in it stays as it is.</summary>
    private static string DecodeFolder(string path)
    {
        if (!path.Contains('&', StringComparison.Ordinal) || path.Any(character => character > '\x7e'))
        {
            return path;
        }

        var text = new StringBuilder();
        for (var index = 0; index < path.Length; index++)
        {
            if (path[index] != '&')
            {
                text.Append(path[index]);
                continue;
            }

            var end = path.IndexOf('-', index);
            if (end < 0)
            {
                return path;
            }

            var encoded = path[(index + 1)..end].Replace(',', '/');
            var bytes = new byte[encoded.Length];
            if (!System.Convert.TryFromBase64String(encoded.PadRight((encoded.Length + 3) / 4 * 4, '='), bytes, out var count) || count % 2 != 0)
            {
                return path;
            }

            text.Append(encoded.Length == 0 ? "&" : Encoding.BigEndianUnicode.GetString(bytes, 0, count));
            index = end;
        }

        return $"{text}";
    }

    private string ReadTarget(string text) => !MailAddressSyntax.TryNormalize(text, out var address) ? throw new ObstacleException(SogoObstacles.Unknown, text)
        : context.RedirectPolicy.Allows(address, context.OwnAddresses) ? address : throw new ObstacleException(SogoObstacles.Target, address);

    private void CheckSupport(IReadOnlyList<RuleCondition> conditions, IReadOnlyList<RuleCondition> exceptions, IReadOnlyList<RuleAction> actions)
    {
        if (conditions.Concat(exceptions).Any(condition => !capabilities.Conditions.Contains(condition.Kind)) || actions.Any(action => !capabilities.Actions.Contains(action.Kind))
            || conditions.Count > FilterLimits.MaxConditions || exceptions.Count > FilterLimits.MaxExceptions || actions.Count > FilterLimits.MaxActions
            || actions.OfType<RedirectToAction>().Any(action => action.Recipients.Count > capabilities.MaxRecipientsPerRule))
        {
            throw new ObstacleException(SogoObstacles.Unsupported);
        }

        if (actions.OfType<DeleteAction>().Any() && context.PathOf(context.TrashFolder) is null)
        {
            throw new ObstacleException(SogoObstacles.Folder);
        }
    }

    [SuppressMessage("Design", "CA1032", Justification = "It never leaves this class.")]
    [SuppressMessage("Design", "CA1064", Justification = "It never leaves this class.")]
    private sealed class ObstacleException(string code, string? detail = null) : Exception
    {
        public string Code => code;

        /// <summary>It is shown to a person, who knows the rest.</summary>
        public string? Detail => detail is { Length: > 300 } ? detail[..300] : detail;
    }
}
