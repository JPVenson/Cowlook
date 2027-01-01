using Cowlook.Client.Core.Services;
using Cowlook.Contracts;

namespace Cowlook.Client.Services;

/// <summary>Says in one sentence what a rule does. Every condition and every action has a complete clause of its own.</summary>
/// <param name="folderName">Name of a folder, or null if it does not exist any more.</param>
/// <param name="categoryName">Name of a category by its keyword.</param>
internal sealed class RuleText(MailText text, Func<Guid, string?> folderName, Func<string, string> categoryName)
{
    /// <summary>A rule that grows by itself can have hundreds. The editor shows them all.</summary>
    private const int MostValues = 5;

    public string Describe(RuleEntry rule)
    {
        var isEvery = rule.Conditions is [{ Type: RuleConditionTypes.All }];
        var when = isEvery ? text["Say.every"] : FilingRules.Ignores(rule) ? text.Format("Say.if", text["Say.ignored"]) : text.Format("Say.if", Join(rule.Conditions.Select(Say), text[rule.Match == "any" ? "Say.or" : "Say.and"]));
        if (rule.Exceptions.Count > 0)
        {
            when = text.Format("Say.unless", when, Join(rule.Exceptions.Select(Say), text["Say.or"]));
        }

        var actions = rule.Actions.Select(Say);
        return text.Format("Say.then", when, Join(rule.StopProcessing ? actions.Append(text["Say.stop"]) : actions, text["Say.and"], isList: true));
    }

    private static string Join(IEnumerable<string> parts, string word, bool isList = false)
    {
        var all = parts.ToArray();
        return isList && all.Length > 2 ? $"{string.Join(", ", all[..^1])} {word} {all[^1]}" : string.Join($" {word} ", all);
    }

    private string Say(RuleCondition condition) => text.Format($"Say.{RuleChoices.KeyOf(condition)}",
        condition.Type is RuleConditionTypes.Size
            ? [text.Size(condition.MinBytes ?? 0), text.Size(condition.MaxBytes ?? 0)]
            : [Values(condition), condition.Name]);

    private string Values(RuleCondition condition)
    {
        var all = condition.Addresses ?? [.. (condition.Values ?? []).Select(value => text.Format("Say.quote", value))];
        return Join(all.Count <= MostValues + 1 ? all : all.Take(MostValues).Append(text.Format("Say.more", all.Count - MostValues)), text["Say.or"], isList: true);
    }

    private string Say(RuleAction action) => text.Format($"Say.{action.Type}", action.Type is RuleActionTypes.RedirectTo
        ? Join(action.Recipients ?? [], text["Say.and"], isList: true)
        : action.Category is { } keyword ? text.Format("Say.quote", categoryName(keyword))
        : action.FolderId is { } id && folderName(id) is { } name ? text.Format("Say.quote", name) : text["FolderGone"]);
}
