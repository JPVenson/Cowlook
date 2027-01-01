using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Rules;

/// <summary>Brings a submitted rule set into the form that is stored, and finds everything that is wrong with it.</summary>
public static class RuleValidation
{
    /// <summary>
    /// Orders the actions of every rule (mark, copy, redirect, final), gives new rules an id, resolves folders and addresses
    /// and drops empty and repeated values.
    /// </summary>
    /// <param name="current">
    /// The stored rules. A folder that no longer exists and a target that is no longer allowed do not block a change elsewhere:
    /// they are refused only where a rule gains them or is switched on.
    /// </param>
    public static Validated<RuleSet> Normalize(RuleSet proposed, RuleSet? current, RuleCapabilities capabilities, FilterContext context)
    {
        ArgumentNullException.ThrowIfNull(proposed);
        ArgumentNullException.ThrowIfNull(capabilities);
        ArgumentNullException.ThrowIfNull(context);
        var issues = new List<FilterIssue>();
        var known = (current?.Rules ?? []).ToDictionary(rule => rule.Id);
        var ids = new HashSet<RuleId>();
        var rules = new List<MailRule>();
        for (var index = 0; index < proposed.Rules.Count; index++)
        {
            var rule = proposed.Rules[index];
            var list = new IssueList(issues, index, rule.Id == default ? null : rule.Id);
            if (rule.Id != default && !ids.Add(rule.Id))
            {
                list.Invalid("/id", FilterIssueCodes.DuplicateId, "Two rules have the same id.");
            }

            var stored = known.GetValueOrDefault(rule.Id);
            var accepted = stored is not null && (stored.Enabled || !rule.Enabled) ? stored : null;
            rules.Add(new RuleNormalizer(list, capabilities, context, accepted).Normalize(rule));
        }

        if (rules.Count > FilterLimits.MaxRules)
        {
            new IssueList(issues).Limit("", FilterIssueCodes.TooMany, $"At most {FilterLimits.MaxRules} rules.");
        }

        return new(new RuleSet(rules, proposed.IncludePrevious), issues);
    }

    private sealed class RuleNormalizer(IssueList issues, RuleCapabilities capabilities, FilterContext context, MailRule? accepted)
    {
        public MailRule Normalize(MailRule rule)
        {
            var name = rule.Name?.Trim() ?? "";
            if (name.Length == 0)
            {
                issues.Invalid("/name", FilterIssueCodes.Required, "A rule needs a name.");
            }
            else if (name.Length > FilterLimits.MaxNameLength)
            {
                issues.Invalid("/name", FilterIssueCodes.TooLong, $"At most {FilterLimits.MaxNameLength} characters.");
            }
            else if (!FilterText.IsSingleLine(name))
            {
                issues.Invalid("/name", FilterIssueCodes.InvalidCharacter, "Line breaks and control characters are not allowed.");
            }

            if (!Enum.IsDefined(rule.Match))
            {
                issues.Invalid("/match", FilterIssueCodes.InvalidValue, "Unknown value.");
            }

            var conditions = Conditions(rule.Conditions, "/conditions", isException: false);
            issues.CheckCount(rule.Conditions?.Count ?? 0, FilterLimits.MaxConditions, "/conditions");
            var exceptions = Conditions(rule.Exceptions, "/exceptions", isException: true);
            if (rule.Exceptions?.Count > FilterLimits.MaxExceptions)
            {
                issues.Limit("/exceptions", FilterIssueCodes.TooMany, $"At most {FilterLimits.MaxExceptions} entries.");
            }

            issues.CheckCount(rule.Actions?.Count ?? 0, FilterLimits.MaxActions, "/actions");
            return rule with
            {
                Id = rule.Id == default ? RuleId.New() : rule.Id,
                Name = name,
                Conditions = conditions,
                Exceptions = exceptions,
                Actions = Actions(rule.Actions)
            };
        }

        private List<RuleCondition> Conditions(IReadOnlyList<RuleCondition>? conditions, string list, bool isException)
        {
            var result = new List<RuleCondition>();
            for (var index = 0; index < (conditions?.Count ?? 0); index++)
            {
                var pointer = $"{list}/{index}";
                var condition = conditions![index];
                if (condition is null)
                {
                    issues.Invalid(pointer, FilterIssueCodes.Required, "The condition is missing.");
                    continue;
                }

                if (!capabilities.Conditions.Contains(condition.Kind))
                {
                    issues.Unsupported(pointer, $"The mail server does not support the condition '{condition.Kind}'.");
                }

                if (condition is AllMessagesCondition && (isException || conditions.Count > 1))
                {
                    issues.Invalid(pointer, FilterIssueCodes.ExclusiveCondition, "\"All messages\" can only stand alone.");
                }

                result.Add(Condition(condition, pointer));
            }

            return result;
        }

        private RuleCondition Condition(RuleCondition condition, string pointer)
        {
            switch (condition)
            {
                case FromCondition from:
                    return new FromCondition(issues.Addresses(from.Addresses, FilterLimits.MaxValues, pointer + "/addresses"));
                case ToCondition to:
                    return new ToCondition(issues.Addresses(to.Addresses, FilterLimits.MaxValues, pointer + "/addresses"));
                case SubjectCondition subject:
                    return new SubjectCondition(issues.Values(subject.Values, pointer + "/values"));
                case SenderAddressCondition sender:
                    return new SenderAddressCondition(issues.Values(sender.Values, pointer + "/values"));
                case RecipientAddressCondition recipient:
                    return new RecipientAddressCondition(issues.Values(recipient.Values, pointer + "/values"));
                case SubjectOrBodyCondition either:
                    return new SubjectOrBodyCondition(issues.Values(either.Values, pointer + "/values"));
                case BodyCondition body:
                    return new BodyCondition(issues.Values(body.Values, pointer + "/values"));
                case HeaderCondition header:
                    var name = header.Name?.Trim() ?? "";
                    if (!FilterText.IsHeaderName(name))
                    {
                        issues.Invalid(pointer + "/name", FilterIssueCodes.InvalidHeaderName, "This is not the name of a header.");
                    }

                    return new HeaderCondition(name, issues.Values(header.Values, pointer + "/values"));
                case SizeCondition size:
                    CheckSize(size, pointer);
                    return size;
                case RecipientIsMeCondition me when !Enum.IsDefined(me.Scope):
                    issues.Invalid(pointer + "/scope", FilterIssueCodes.InvalidValue, "Unknown value.");
                    return me;
                default:
                    return condition;
            }
        }

        private void CheckSize(SizeCondition size, string pointer)
        {
            if (size is { MinBytes: null, MaxBytes: null })
            {
                issues.Invalid(pointer, FilterIssueCodes.Required, "At least one bound is needed.");
            }

            if (size.MinBytes is < 1 or > FilterLimits.MaxSizeBytes)
            {
                issues.Invalid(pointer + "/minBytes", FilterIssueCodes.OutOfRange, "The size is out of range.");
            }

            if (size.MaxBytes is < 1 or > FilterLimits.MaxSizeBytes || size.MaxBytes < size.MinBytes)
            {
                issues.Invalid(pointer + "/maxBytes", FilterIssueCodes.OutOfRange, "The size is out of range.");
            }
        }

        private List<RuleAction> Actions(IReadOnlyList<RuleAction>? actions)
        {
            bool isRead = false, isFlagged = false;
            var categories = new List<string>();
            var copies = new List<CopyToFolderAction>();
            var recipients = new List<IReadOnlyList<string>>();
            RuleAction? final = null;
            for (var index = 0; index < (actions?.Count ?? 0); index++)
            {
                var pointer = $"/actions/{index}";
                var action = actions![index];
                if (action is null)
                {
                    issues.Invalid(pointer, FilterIssueCodes.Required, "The action is missing.");
                    continue;
                }

                if (!capabilities.Actions.Contains(action.Kind))
                {
                    issues.Unsupported(pointer, $"The mail server does not support the action '{action.Kind}'.");
                }

                switch (action)
                {
                    case MarkAsReadAction:
                        isRead = true;
                        break;
                    case FlagAction:
                        isFlagged = true;
                        break;
                    case CategorizeAction categorize:
                        var keyword = Category(categorize.Category, pointer + "/category");
                        if (!categories.Contains(keyword))
                        {
                            categories.Add(keyword);
                        }

                        break;
                    case CopyToFolderAction copy:
                        if (copies.All(other => other.FolderId != copy.FolderId))
                        {
                            copies.Add(new CopyToFolderAction(copy.FolderId, ResolveFolder(copy.FolderId, pointer)));
                        }

                        break;
                    case RedirectToAction redirect:
                        var stored = accepted?.Actions.OfType<RedirectToAction>().SelectMany(target => target.Recipients).ToArray() ?? [];
                        recipients.Add(issues.Targets(
                            redirect.Recipients, capabilities.MaxRecipientsPerRule, stored, context, pointer + "/recipients"));
                        break;
                    default:
                        var normalized = Final(action, pointer);
                        if (final is not null && final != normalized)
                        {
                            issues.Invalid(pointer, FilterIssueCodes.SeveralFinalActions, "A message can be moved, deleted or marked as junk only once.");
                        }

                        final ??= normalized;
                        break;
                }
            }

            // Each list was checked by itself. Together they can still be too long.
            var targets = recipients.SelectMany(list => list).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            if (targets.Length > capabilities.MaxRecipientsPerRule && recipients.All(list => list.Count <= capabilities.MaxRecipientsPerRule))
            {
                issues.Limit("/actions", FilterIssueCodes.TooMany, $"At most {capabilities.MaxRecipientsPerRule} recipients.");
            }

            return
            [
                .. isRead ? [new MarkAsReadAction()] : Array.Empty<RuleAction>(),
                .. isFlagged ? [new FlagAction()] : Array.Empty<RuleAction>(),
                .. categories.Select(category => new CategorizeAction(category)),
                .. copies,
                .. targets.Length > 0 ? [new RedirectToAction(targets)] : Array.Empty<RuleAction>(),
                .. final is not null ? [final] : Array.Empty<RuleAction>()
            ];
        }

        /// <summary>The mail server does not tell upper from lower case in a keyword, and categories are in lower case.</summary>
        private string Category(string? keyword, string pointer)
        {
            var result = keyword?.Trim().ToLowerInvariant() ?? "";
            if (!FilterText.IsCategory(result))
            {
                issues.Invalid(pointer, result.Length == 0 ? FilterIssueCodes.Required : FilterIssueCodes.InvalidValue, "This is not the keyword of a category.");
            }

            return result;
        }

        private RuleAction Final(RuleAction action, string pointer)
        {
            if (action is MoveToFolderAction move)
            {
                if (move.FolderId == context.TrashFolder)
                {
                    return new DeleteAction();
                }

                return move.FolderId == context.JunkFolder
                    ? new MarkAsJunkAction()
                    : new MoveToFolderAction(move.FolderId, ResolveFolder(move.FolderId, pointer));
            }

            var folder = action is DeleteAction ? context.TrashFolder : context.JunkFolder;
            if (context.PathOf(folder) is null && accepted?.Actions.Contains(action) != true)
            {
                issues.Invalid(pointer, FilterIssueCodes.FolderNotFound, "The account has no folder for this.");
            }

            return action;
        }

        private string? ResolveFolder(FolderId id, string pointer)
        {
            if (context.PathOf(id) is { } path)
            {
                return path;
            }

            var stored = accepted?.Actions.Select(action => action switch
            {
                MoveToFolderAction move when move.FolderId == id => move.FolderPath,
                CopyToFolderAction copy when copy.FolderId == id => copy.FolderPath,
                _ => null
            }).FirstOrDefault(value => value is not null);
            if (stored is null)
            {
                issues.Invalid(pointer + "/folderId", FilterIssueCodes.FolderNotFound, "This folder does not exist.");
            }

            return stored;
        }
    }
}
